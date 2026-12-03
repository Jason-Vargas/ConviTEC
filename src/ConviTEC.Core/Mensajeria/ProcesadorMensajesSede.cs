using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Reservas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Core.Mensajeria;

/// <summary>
/// Recibe cada mensaje que llega a la sede y lo dirige según su tipo:
/// <list type="bullet">
/// <item>SolicitudReserva → <see cref="ParticipanteReservas.ReservarAsync"/> y responde RespuestaReserva a quien la pidió.</item>
/// <item>RespuestaReserva → <see cref="GestorRespuestasPendientes"/> (despierta al coordinador que espera).</item>
/// <item>ConfirmarReserva / LiberarReserva → participante (idempotente por IdMensaje y por estado).</item>
/// <item>ActualizacionInventario de OTRA sede → reemplaza la copia de esa sede en el inventario global
/// (se ignoran las más viejas que la guardada).</item>
/// <item>ActualizacionEstadisticas de OTRA sede → guarda su copia de estadísticas (ventas y pedidos entregados).</item>
/// <item>SolicitudSincronizacion de otra sede → le responde con la instantánea del inventario local y con sus estadísticas.</item>
/// </list>
/// <para>
/// Errores: los mensajes con datos inválidos se registran en el log y se descartan (no se relanza la excepción, para que
/// el broker no los reintente sin fin). Los errores de disco (<see cref="ErrorPersistenciaException"/>) sí se relanzan:
/// son transitorios y el bus puede reintentar la entrega.
/// </para>
/// </summary>
public sealed class ProcesadorMensajesSede
{
    private readonly IRepositorioSede _repositorio;
    private readonly ParticipanteReservas _participante;
    private readonly GestorRespuestasPendientes _gestor;
    private readonly IBusMensajes _bus;
    private readonly ILogger<ProcesadorMensajesSede> _logger;
    private readonly SincronizadorEstadisticas? _estadisticas;

    public ProcesadorMensajesSede(IRepositorioSede repositorio, ParticipanteReservas participante,
        GestorRespuestasPendientes gestor, IBusMensajes bus, ILogger<ProcesadorMensajesSede> logger,
        SincronizadorEstadisticas? estadisticas = null)
    {
        _estadisticas = estadisticas;   // Opcional: sin él la sede no intercambia estadísticas globales.
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _participante = participante ?? throw new ArgumentNullException(nameof(participante));
        _gestor = gestor ?? throw new ArgumentNullException(nameof(gestor));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string CodigoSede => _repositorio.CodigoSede;

    /// <summary>Registra este procesador como manejador de los mensajes entrantes del bus.</summary>
    public void Conectar() => _bus.EstablecerManejador(ProcesarAsync);

    /// <summary>
    /// Al arrancar (o al reconectar): publica el inventario y las estadísticas propios y pide a todas las sedes lo suyo.
    /// Mejor esfuerzo: sin broker solo se registra la advertencia.
    /// </summary>
    public async Task SincronizarAsync(CancellationToken cancelacion = default)
    {
        await _participante.PublicarInventarioAsync(null, cancelacion).ConfigureAwait(false);
        if (_estadisticas is not null)
        {
            await _estadisticas.PublicarAsync(null, cancelacion).ConfigureAwait(false);
        }
        try
        {
            await _bus.PublicarAsync(MensajeSede.Crear(CodigoSede, null, new SolicitudSincronizacionCarga()), cancelacion)
                .ConfigureAwait(false);
        }
        catch (ComunicacionNoDisponibleException ex)
        {
            _logger.LogWarning("No se pudo solicitar la sincronización de inventarios: {Error}", ex.Message);
        }
    }

    public async Task ProcesarAsync(MensajeSede mensaje, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(mensaje);

        if (mensaje.SedeDestino is not null && mensaje.SedeDestino != CodigoSede)
        {
            _logger.LogWarning("Mensaje {Mensaje} dirigido a otra sede llegó a {Sede}; se descarta.", mensaje, CodigoSede);
            return;
        }
        if (mensaje.EsDifusion && mensaje.SedeOrigen == CodigoSede)
        {
            return; // Eco de una difusión propia (el exchange fanout también la entrega a quien la envió).
        }

        try
        {
            switch (mensaje.Carga)
            {
                case SolicitudReservaCarga solicitud:
                    await ResponderSolicitudAsync(mensaje, solicitud, cancelacion).ConfigureAwait(false);
                    break;
                case RespuestaReservaCarga:
                    if (!_gestor.EntregarRespuesta(mensaje))
                    {
                        _logger.LogInformation("Respuesta {Mensaje} sin solicitud pendiente (llegó tarde o es duplicada).", mensaje);
                    }
                    break;
                case ConfirmarReservaCarga confirmar:
                    await _participante.ConfirmarAsync(confirmar.IdPedido!, mensaje.IdMensaje, cancelacion).ConfigureAwait(false);
                    break;
                case LiberarReservaCarga liberar:
                    await _participante.LiberarAsync(liberar.IdPedido!, mensaje.SedeOrigen, liberar.Motivo, mensaje.IdMensaje, cancelacion)
                        .ConfigureAwait(false);
                    break;
                case ActualizacionInventarioCarga actualizacion:
                    ActualizarCopiaRemota(mensaje, actualizacion);
                    break;
                case ActualizacionEstadisticasCarga estadisticas:
                    _estadisticas?.Recibir(mensaje, estadisticas);
                    break;
                case SolicitudSincronizacionCarga:
                    await _participante.PublicarInventarioAsync(mensaje.SedeOrigen, cancelacion).ConfigureAwait(false);
                    if (_estadisticas is not null)
                    {
                        await _estadisticas.PublicarAsync(mensaje.SedeOrigen, cancelacion).ConfigureAwait(false);
                    }
                    break;
                default:
                    _logger.LogWarning("Mensaje {Mensaje} con carga no soportada; se descarta.", mensaje);
                    break;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Datos inválidos de otra sede: registrar y descartar.
            _logger.LogError(ex, "Mensaje {Mensaje} inválido; se descarta.", mensaje);
        }
    }

    private async Task ResponderSolicitudAsync(MensajeSede mensaje, SolicitudReservaCarga solicitud, CancellationToken cancelacion)
    {
        RespuestaReservaCarga respuesta = await _participante
            .ReservarAsync(solicitud.IdPedido ?? string.Empty, mensaje.SedeOrigen, solicitud.Lineas, mensaje.IdMensaje, cancelacion)
            .ConfigureAwait(false);

        try
        {
            await _bus.PublicarAsync(MensajeSede.Crear(CodigoSede, mensaje.SedeOrigen, respuesta, idCorrelacion: mensaje.IdMensaje),
                cancelacion).ConfigureAwait(false);
        }
        catch (ComunicacionNoDisponibleException ex)
        {
            // La reserva quedó guardada; si el coordinador no recibe respuesta, la tratará como rechazo y enviará la liberación.
            _logger.LogWarning("No se pudo responder la solicitud {Mensaje}: {Error}", mensaje, ex.Message);
        }
    }

    private void ActualizarCopiaRemota(MensajeSede mensaje, ActualizacionInventarioCarga actualizacion)
    {
        if (mensaje.SedeOrigen == CodigoSede)
        {
            return; // Nunca se guarda la propia sede como remota.
        }
        if (_repositorio.IntentarObtenerInventarioRemoto(mensaje.SedeOrigen, out InventarioRemoto? actual) &&
            actual.FechaActualizacion > mensaje.Timestamp)
        {
            _logger.LogInformation("Actualización de {Sede} más vieja que la guardada; se ignora.", mensaje.SedeOrigen);
            return;
        }

        // Se omiten existencias inválidas o repetidas sin descartar toda la actualización.
        var existencias = new ArbolAVL<string, ExistenciaRemota>();
        foreach (ExistenciaPublicadaCarga? publicada in actualizacion.Existencias ?? Array.Empty<ExistenciaPublicadaCarga?>())
        {
            try
            {
                if (publicada is null)
                {
                    throw new ArgumentException("existencia nula");
                }
                var producto = new Producto(publicada.CodigoProducto!, publicada.Nombre!, publicada.Descripcion,
                    publicada.Categoria!, publicada.Precio);
                if (!existencias.IntentarInsertar(producto.Codigo, new ExistenciaRemota(producto, publicada.CantidadDisponible)))
                {
                    throw new ArgumentException($"producto {producto.Codigo} repetido");
                }
            }
            catch (ArgumentException ex)
            {
                _logger.LogWarning("Existencia inválida en la actualización de {Sede}: {Error}", mensaje.SedeOrigen, ex.Message);
            }
        }

        _repositorio.ActualizarInventarioRemoto(new InventarioRemoto(mensaje.SedeOrigen, mensaje.Timestamp, existencias.ValoresInOrden()));
        _logger.LogDebug("Inventario de {Sede} actualizado ({Productos} productos).", mensaje.SedeOrigen, existencias.Conteo);
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Inventarios;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Core.Reservas;

/// <summary>
/// Lado COORDINADOR del protocolo de dos fases (lo ejecuta la sede que recibió el pedido).
/// <list type="number">
/// <item><b>Fase 1</b> (<see cref="ReservarAsync"/>): envía SolicitudReserva a cada sede asignada EN PARALELO y espera
/// cada RespuestaReserva (correlacionada por IdCorrelacion) con un plazo (p. ej. 5 s).</item>
/// <item>Si TODAS aceptan, el llamador continúa con <see cref="ConfirmarAsync"/> (fase 2 éxito).</item>
/// <item>Si alguna rechaza, no responde a tiempo o no se le pudo enviar: el pedido falla y se envía LiberarReserva a las
/// que aceptaron y a las que no respondieron (pudieron reservar tarde). A las que rechazaron no hace falta.</item>
/// </list>
/// La sede local no se habla a sí misma por RabbitMQ: su parte se reserva directamente con el <see cref="ParticipanteReservas"/>
/// local, que usa el mismo cerrojo que las solicitudes remotas.
/// </summary>
public sealed class CoordinadorReservas
{
    private readonly IBusMensajes _bus;
    private readonly ParticipanteReservas _participanteLocal;
    private readonly GestorRespuestasPendientes _gestor;
    private readonly TimeSpan _plazoRespuesta;
    private readonly ILogger<CoordinadorReservas> _logger;

    public CoordinadorReservas(IBusMensajes bus, ParticipanteReservas participanteLocal, GestorRespuestasPendientes gestor,
        TimeSpan plazoRespuesta, ILogger<CoordinadorReservas> logger)
    {
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _participanteLocal = participanteLocal ?? throw new ArgumentNullException(nameof(participanteLocal));
        _gestor = gestor ?? throw new ArgumentNullException(nameof(gestor));
        if (plazoRespuesta <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(plazoRespuesta), plazoRespuesta, "El plazo de respuesta debe ser positivo.");
        }
        _plazoRespuesta = plazoRespuesta;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string CodigoSede => _participanteLocal.CodigoSede;

    // =====================================================================
    // Fase 1
    // =====================================================================

    public async Task<ResultadoReservaDistribuida> ReservarAsync(string idPedido, AsignacionReserva[] asignaciones,
        CancellationToken cancelacion = default)
    {
        string pedido = ValidarPedido(idPedido);
        ValidarAsignaciones(asignaciones);

        // Todas las solicitudes salen a la vez; el tiempo total es el de la sede más lenta, no la suma.
        var tareas = new Task<RespuestaSedeReserva>[asignaciones.Length];
        for (int i = 0; i < asignaciones.Length; i++)
        {
            tareas[i] = SolicitarASedeAsync(pedido, asignaciones[i], cancelacion);
        }
        RespuestaSedeReserva[] respuestas = await Task.WhenAll(tareas).ConfigureAwait(false);

        var fallidas = new ListaEnlazada<string>();
        var aLiberar = new ListaEnlazada<string>();
        foreach (RespuestaSedeReserva respuesta in respuestas)
        {
            if (respuesta.Aceptada)
            {
                aLiberar.AgregarAlFinal(respuesta.CodigoSede);
                continue;
            }
            fallidas.AgregarAlFinal(respuesta.ToString());
            if (respuesta.Estado == EstadoRespuestaSede.SinRespuesta)
            {
                aLiberar.AgregarAlFinal(respuesta.CodigoSede); // Pudo reservar después del plazo.
            }
        }

        if (fallidas.EstaVacia)
        {
            _logger.LogInformation("Pedido {Pedido}: todas las sedes reservaron ({Cantidad}).", pedido, respuestas.Length);
            return new ResultadoReservaDistribuida(pedido, true, null, respuestas, null);
        }

        string motivo = $"No se pudo reservar en todas las sedes: {string.Join("; ", fallidas.ToArray())}";
        _logger.LogWarning("Pedido {Pedido}: {Motivo}. Liberando {Sedes}.", pedido, motivo, string.Join(", ", aLiberar.ToArray()));
        ResultadoFaseDos liberacion = await LiberarAsync(pedido, aLiberar.ToArray(), motivo, cancelacion).ConfigureAwait(false);
        return new ResultadoReservaDistribuida(pedido, false, motivo, respuestas, liberacion);
    }

    private async Task<RespuestaSedeReserva> SolicitarASedeAsync(string pedido, AsignacionReserva asignacion,
        CancellationToken cancelacion)
    {
        LineaSolicitadaCarga?[] lineas = ALineasSolicitadas(asignacion.ObtenerLineas());

        if (asignacion.CodigoSede == CodigoSede)
        {
            RespuestaReservaCarga local = await _participanteLocal
                .ReservarAsync(pedido, CodigoSede, lineas, idMensaje: null, cancelacion).ConfigureAwait(false);
            return RespuestaSedeReserva.DesdeCarga(CodigoSede, local);
        }

        MensajeSede solicitud = MensajeSede.Crear(CodigoSede, asignacion.CodigoSede,
            new SolicitudReservaCarga { IdPedido = pedido, Lineas = lineas });
        Task<MensajeSede?> espera = _gestor.Registrar(solicitud.IdMensaje, _plazoRespuesta, cancelacion);

        try
        {
            await _bus.PublicarAsync(solicitud, cancelacion).ConfigureAwait(false);
        }
        catch (ComunicacionNoDisponibleException ex)
        {
            _gestor.Descartar(solicitud.IdMensaje);
            return new RespuestaSedeReserva(asignacion.CodigoSede, EstadoRespuestaSede.ErrorComunicacion,
                $"no se pudo enviar la solicitud ({ex.Message})", Array.Empty<ResultadoLineaCarga>());
        }

        MensajeSede? respuesta = await espera.ConfigureAwait(false);
        if (respuesta is null)
        {
            return new RespuestaSedeReserva(asignacion.CodigoSede, EstadoRespuestaSede.SinRespuesta,
                $"no respondió en {_plazoRespuesta.TotalSeconds:0.#} s", Array.Empty<ResultadoLineaCarga>());
        }

        if (respuesta.Carga is not RespuestaReservaCarga carga ||
            !string.Equals(carga.IdPedido?.Trim(), pedido, StringComparison.OrdinalIgnoreCase))
        {
            // Respuesta incoherente: por seguridad se trata como "sin respuesta" (se le enviará la liberación).
            _logger.LogWarning("Respuesta incoherente de {Sede} para {Pedido}: {Mensaje}", asignacion.CodigoSede, pedido, respuesta);
            return new RespuestaSedeReserva(asignacion.CodigoSede, EstadoRespuestaSede.SinRespuesta,
                "respuesta inválida", Array.Empty<ResultadoLineaCarga>());
        }
        return RespuestaSedeReserva.DesdeCarga(asignacion.CodigoSede, carga);
    }

    // =====================================================================
    // Fase 2
    // =====================================================================

    /// <summary>Envía ConfirmarReserva a cada sede (la local se confirma directamente).</summary>
    public Task<ResultadoFaseDos> ConfirmarAsync(string idPedido, string[] sedes, CancellationToken cancelacion = default)
    {
        string pedido = ValidarPedido(idPedido);
        return NotificarAsync(pedido, sedes, cancelacion,
            local => _participanteLocal.ConfirmarAsync(pedido, null, cancelacion),
            () => new ConfirmarReservaCarga { IdPedido = pedido });
    }

    /// <summary>Envía LiberarReserva a cada sede (la local se libera directamente).</summary>
    public Task<ResultadoFaseDos> LiberarAsync(string idPedido, string[] sedes, string? motivo, CancellationToken cancelacion = default)
    {
        string pedido = ValidarPedido(idPedido);
        return NotificarAsync(pedido, sedes, cancelacion,
            local => _participanteLocal.LiberarAsync(pedido, CodigoSede, motivo, null, cancelacion),
            () => new LiberarReservaCarga { IdPedido = pedido, Motivo = motivo });
    }

    private async Task<ResultadoFaseDos> NotificarAsync(string pedido, string[] sedes, CancellationToken cancelacion,
        Func<string, Task<ResultadoOperacionReserva>> aplicarLocal, Func<CargaMensaje> crearCarga)
    {
        ArgumentNullException.ThrowIfNull(sedes);
        var notificadas = new ListaEnlazada<string>();
        var conError = new ListaEnlazada<string>();
        var yaVistas = new ArbolAVL<string, bool>();

        foreach (string? sede in sedes)
        {
            if (string.IsNullOrWhiteSpace(sede))
            {
                continue;
            }
            string codigo = sede.Trim().ToUpperInvariant();
            if (!yaVistas.IntentarInsertar(codigo, true))
            {
                continue; // Sede repetida: se notifica una sola vez.
            }

            if (codigo == CodigoSede)
            {
                await aplicarLocal(codigo).ConfigureAwait(false);
                notificadas.AgregarAlFinal(codigo);
                continue;
            }

            try
            {
                await _bus.PublicarAsync(MensajeSede.Crear(CodigoSede, codigo, crearCarga()), cancelacion).ConfigureAwait(false);
                notificadas.AgregarAlFinal(codigo);
            }
            catch (ComunicacionNoDisponibleException ex)
            {
                _logger.LogError("No se pudo notificar a {Sede} sobre el pedido {Pedido}: {Error}", codigo, pedido, ex.Message);
                conError.AgregarAlFinal(codigo);
            }
        }
        return new ResultadoFaseDos(notificadas.ToArray(), conError.ToArray());
    }

    // =====================================================================
    // Validación y conversión
    // =====================================================================

    private static string ValidarPedido(string idPedido)
    {
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            throw new ArgumentException("El Id del pedido es obligatorio.", nameof(idPedido));
        }
        return idPedido.Trim().ToUpperInvariant();
    }

    private static void ValidarAsignaciones(AsignacionReserva[] asignaciones)
    {
        ArgumentNullException.ThrowIfNull(asignaciones);
        if (asignaciones.Length == 0)
        {
            throw new ArgumentException("Debe haber al menos una sede asignada.", nameof(asignaciones));
        }
        var sedes = new ArbolAVL<string, bool>();
        for (int i = 0; i < asignaciones.Length; i++)
        {
            AsignacionReserva asignacion = asignaciones[i]
                ?? throw new ArgumentException($"La asignación {i} es nula.", nameof(asignaciones));
            if (!sedes.IntentarInsertar(asignacion.CodigoSede, true))
            {
                throw new ArgumentException($"La sede {asignacion.CodigoSede} aparece en dos asignaciones; combine sus líneas.",
                    nameof(asignaciones));
            }
        }
    }

    private static LineaSolicitadaCarga?[] ALineasSolicitadas(LineaReserva[] lineas)
    {
        var resultado = new LineaSolicitadaCarga?[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            resultado[i] = new LineaSolicitadaCarga { CodigoProducto = lineas[i].CodigoProducto, Cantidad = lineas[i].Cantidad };
        }
        return resultado;
    }
}

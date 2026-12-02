using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Core.Persistencia;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Intercambio de estadísticas entre sedes, con el mismo patrón que el inventario global:
/// <list type="bullet">
/// <item><see cref="PublicarAsync"/>: difunde (o envía a una sede) la instantánea COMPLETA de esta sede. Se llama al conectar,
/// al responder una solicitud de sincronización y después de cada entrega que genera ventas. Mejor esfuerzo: sin broker
/// solo se registra la advertencia (la siguiente publicación corrige).</item>
/// <item><see cref="Recibir"/>: guarda la copia de OTRA sede. Ignora las instantáneas más viejas que la guardada, nunca guarda
/// a la propia sede como remota y omite (con advertencia) los registros inválidos o repetidos, sin caerse.</item>
/// </list>
/// </summary>
public sealed class SincronizadorEstadisticas
{
    private readonly ServicioEstadisticasGlobales _estadisticas;
    private readonly IRepositorioEstadisticasGlobales _remotas;
    private readonly IBusMensajes _bus;
    private readonly ILogger<SincronizadorEstadisticas> _logger;

    public SincronizadorEstadisticas(ServicioEstadisticasGlobales estadisticas, IRepositorioEstadisticasGlobales remotas,
        IBusMensajes bus, ILogger<SincronizadorEstadisticas> logger)
    {
        _estadisticas = estadisticas ?? throw new ArgumentNullException(nameof(estadisticas));
        _remotas = remotas ?? throw new ArgumentNullException(nameof(remotas));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string CodigoSede => _estadisticas.CodigoSede;

    /// <summary>Publica la instantánea de esta sede: a todas (difusión) si <paramref name="sedeDestino"/> es null, o solo a esa sede.</summary>
    public async Task PublicarAsync(string? sedeDestino, CancellationToken cancelacion = default)
    {
        try
        {
            ActualizacionEstadisticasCarga carga = _estadisticas.CrearInstantaneaLocal().ACarga();
            await _bus.PublicarAsync(MensajeSede.Crear(CodigoSede, sedeDestino, carga), cancelacion).ConfigureAwait(false);
        }
        catch (ComunicacionNoDisponibleException ex)
        {
            _logger.LogWarning("No se pudieron publicar las estadísticas de {Sede}: {Error}", CodigoSede, ex.Message);
        }
    }

    /// <summary>Guarda la copia de las estadísticas de la sede que envió el mensaje (si corresponde).</summary>
    public void Recibir(MensajeSede mensaje, ActualizacionEstadisticasCarga carga)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        ArgumentNullException.ThrowIfNull(carga);

        if (mensaje.SedeOrigen == CodigoSede)
        {
            return; // Nunca se guarda la propia sede como remota.
        }
        if (_remotas.IntentarObtenerEstadisticasRemotas(mensaje.SedeOrigen, out EstadisticasSede? actual) &&
            actual.FechaActualizacion > mensaje.Timestamp)
        {
            _logger.LogInformation("Estadísticas de {Sede} más viejas que las guardadas; se ignoran.", mensaje.SedeOrigen);
            return;
        }

        EstadisticasSede recibidas = EstadisticasSede.Desde(mensaje.SedeOrigen, mensaje.Timestamp, carga,
            advertencia => _logger.LogWarning("{Advertencia}", advertencia));
        _remotas.ActualizarEstadisticasRemotas(recibidas);
        _logger.LogDebug("Estadísticas de {Sede} actualizadas ({Productos} productos, {Pedidos} pedidos).", mensaje.SedeOrigen,
            recibidas.ObtenerIngresos().Length, recibidas.ObtenerPedidosEntregados().Length);
    }
}

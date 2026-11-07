using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Messaging;
using Microsoft.Extensions.Hosting;

namespace ConviTEC.Web.Infraestructura;

/// <summary>
/// Servicio en segundo plano que conecta la sede a RabbitMQ sin bloquear el arranque de la API:
/// registra el procesador de mensajes, conecta con reintentos y, cada vez que (re)conecta, publica el inventario
/// propio y pide el de las demás (SolicitudSincronizacion).
/// </summary>
public sealed class ServicioMensajeriaSede : BackgroundService
{
    private readonly BusRabbitMq _bus;
    private readonly ProcesadorMensajesSede _procesador;

    public ServicioMensajeriaSede(BusRabbitMq bus, ProcesadorMensajesSede procesador)
    {
        _bus = bus;
        _procesador = procesador;
    }

    protected override Task ExecuteAsync(CancellationToken detener)
    {
        _procesador.Conectar();
        _bus.Conectado += () => _procesador.SincronizarAsync(detener);
        return _bus.IniciarAsync(detener);
    }
}

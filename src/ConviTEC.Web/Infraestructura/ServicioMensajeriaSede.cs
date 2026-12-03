using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Pedidos;
using ConviTEC.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Web.Infraestructura;

/// <summary>
/// Servicio en segundo plano de la sede:
/// <list type="number">
/// <item>Al arrancar: genera las ventas que hayan quedado pendientes (pedidos entregados sin venta).</item>
/// <item>Conecta a RabbitMQ con reintentos, sin bloquear el arranque de la API.</item>
/// <item>Cada vez que (re)conecta: publica el inventario propio, pide el de las demás sedes y recupera los pedidos
/// interrumpidos (cancela los que quedaron a medio reservar y reenvía confirmaciones pendientes).</item>
/// </list>
/// </summary>
public sealed class ServicioMensajeriaSede : BackgroundService
{
    private readonly BusRabbitMq _bus;
    private readonly ProcesadorMensajesSede _procesador;
    private readonly ServicioPedidos _pedidos;
    private readonly ServicioEntregas _entregas;
    private readonly ILogger<ServicioMensajeriaSede> _logger;

    public ServicioMensajeriaSede(BusRabbitMq bus, ProcesadorMensajesSede procesador, ServicioPedidos pedidos,
        ServicioEntregas entregas, ILogger<ServicioMensajeriaSede> logger)
    {
        _bus = bus;
        _procesador = procesador;
        _pedidos = pedidos;
        _entregas = entregas;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken detener)
    {
        int ventas = _entregas.RegistrarVentasFaltantes();
        if (ventas > 0)
        {
            _logger.LogWarning("Se registraron {Ventas} venta(s) que habían quedado pendientes.", ventas);
        }

        _procesador.Conectar();
        _bus.Conectado += () => AlConectarAsync(detener);
        return IniciarYVigilarAsync(detener);
    }

    /// <summary>Conecta y, ya conectado, vuelve a verificar cada 30 s que no haya otra instancia de esta misma sede.</summary>
    private async Task IniciarYVigilarAsync(CancellationToken detener)
    {
        await _bus.IniciarAsync(detener).ConfigureAwait(false);
        using var reloj = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await reloj.WaitForNextTickAsync(detener).ConfigureAwait(false))
            {
                await _bus.VerificarInstanciaUnicaAsync(detener).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Apagado de la aplicación.
        }
    }

    private async Task AlConectarAsync(CancellationToken detener)
    {
        await _procesador.SincronizarAsync(detener).ConfigureAwait(false);
        ResultadoRecuperacion recuperacion = await _pedidos.RecuperarAsync(detener).ConfigureAwait(false);
        if (recuperacion.PedidosCancelados > 0 || recuperacion.ConfirmacionesReenviadas > 0)
        {
            _logger.LogInformation("Recuperación: {Cancelados} pedido(s) interrumpido(s) cancelado(s), {Confirmaciones} confirmación(es) reenviada(s).",
                recuperacion.PedidosCancelados, recuperacion.ConfirmacionesReenviadas);
        }
    }
}

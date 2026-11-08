using System;
using System.Threading.Tasks;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Pedidos;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Tests.Mensajeria;

namespace ConviTEC.Tests.Servicios;

/// <summary>
/// Estadísticas sobre el flujo real: pedidos registrados por <see cref="ServicioPedidos"/> y entregados por
/// <see cref="ServicioEntregas"/> en la red oficial (bus en memoria, sin RabbitMQ).
/// </summary>
public sealed class ServicioEstadisticasIntegracionTests : IAsyncLifetime
{
    private readonly EntornoSedes _entorno = new();
    private SedePrueba _sjo = null!;

    public async Task InitializeAsync()
    {
        _sjo = _entorno.Sede("SJO");
        _entorno.Sede("ALA");
        _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync();
    }

    public Task DisposeAsync()
    {
        _entorno.Dispose();
        return Task.CompletedTask;
    }

    private async Task<ResultadoRegistroPedido> Registrar(string destino, string producto, int cantidad)
    {
        return await _sjo.Pedidos.RegistrarPedidoAsync(new[] { new LineaSolicitud(producto, cantidad) }, destino);
    }

    [Fact]
    public async Task RecorridoCompleto_ProduceVentasIngresosEstrellaYPeoresPedidos()
    {
        Assert.True((await Registrar("Heredia", "P001", 2)).Aceptado);   // 2700 / tramo 20  = 135 ₡/min
        Assert.True((await Registrar("Cartago", "P001", 1)).Aceptado);   // 1350 / tramo 65  ≈ 20,77 ₡/min
        Assert.True((await Registrar("Limón", "P002", 1)).Aceptado);     // 3200 / tramo 135 ≈ 23,70 ₡/min
        Assert.True((await Registrar("San José", "P001", 1)).Aceptado);  // 1350 en la propia sede: tramo 0.
        Assert.False((await Registrar("Cañas", "P001", 1)).Aceptado);    // Inalcanzable → Cancelado.

        Assert.Equal(4, _sjo.Estadisticas.ObtenerPedidosPendientes().Length);
        Assert.Empty(_sjo.Estadisticas.ObtenerHistorialVentas());

        _sjo.Entregas.EjecutarRecorridoCompleto(DateTime.Now.AddMinutes(1));

        Assert.Empty(_sjo.Estadisticas.ObtenerPedidosPendientes());
        Assert.Equal(5, _sjo.Estadisticas.ObtenerHistorialPedidos().Length);
        Assert.Single(_sjo.Estadisticas.ObtenerHistorialPedidos(EstadoPedido.Cancelado));

        Venta[] ventas = _sjo.Estadisticas.ObtenerHistorialVentas(OrdenFecha.Ascendente);
        Assert.Equal(4, ventas.Length);
        for (int i = 1; i < ventas.Length; i++)
        {
            Assert.True(ventas[i - 1].Fecha <= ventas[i].Fecha);
        }
        Assert.Equal(2700m + 1350m + 3200m + 1350m, _sjo.Estadisticas.ObtenerIngresosTotales());

        ResultadoProductoEstrella estrella = _sjo.Estadisticas.ObtenerProductoEstrella();
        Assert.Equal("P001", estrella.Principal!.CodigoProducto);  // Arroz: 4 u = ₡5400 frente a ₡3200 del café.
        Assert.Equal("Arroz", estrella.Principal.NombreProducto);
        Assert.Equal(5400m, estrella.IngresosMaximos);

        ResultadoPeoresPedidos peores = _sjo.Estadisticas.ObtenerPeoresPedidos(2);
        RendimientoPedido[] ranking = peores.ObtenerPeores();
        Assert.Equal("Cartago", ranking[0].Pedido.DestinoEntrega);
        Assert.Equal("Limón", ranking[1].Pedido.DestinoEntrega);
        Assert.Equal(3, peores.TotalEvaluados);
        RendimientoPedido sinTraslado = Assert.Single(peores.ObtenerSinTraslado());
        Assert.Equal("San José", sinTraslado.Pedido.DestinoEntrega);
    }
}

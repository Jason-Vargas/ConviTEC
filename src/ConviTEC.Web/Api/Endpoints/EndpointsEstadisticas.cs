using ConviTEC.Core.Estadisticas;
using ConviTEC.Domain.Ventas;
using ConviTEC.Web.Api.Dtos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Web.Api.Endpoints;

/// <summary>
/// Ventas y estadísticas: GET /api/ventas (?orden=), /api/estadisticas/producto-estrella,
/// /api/estadisticas/ingresos-por-producto y /api/estadisticas/peores-pedidos (?n=5).
/// </summary>
public static class EndpointsEstadisticas
{
    /// <summary>Máximo de pedidos que se puede pedir en el ranking de peores pedidos.</summary>
    public const int MaximoPeoresPedidos = 1000;

    public static void Mapear(IEndpointRouteBuilder rutas)
    {
        rutas.MapGet("/api/ventas", (string? orden, ServicioEstadisticas estadisticas) =>
        {
            Venta[] ventas = estadisticas.ObtenerHistorialVentas(LectorParametros.Orden(orden));
            return Results.Ok(new HistorialVentasDto(estadisticas.ObtenerIngresosTotales(), ventas.Length, MapeadorDtos.Ventas(ventas)));
        });

        rutas.MapGet("/api/estadisticas/producto-estrella", (ServicioEstadisticas estadisticas) =>
        {
            ResultadoProductoEstrella estrella = estadisticas.ObtenerProductoEstrella();
            IngresoProductoDto[] productos = MapeadorDtos.Ingresos(estrella.ObtenerProductos());
            string mensaje = !estrella.HayVentas
                ? "Todavía no hay ventas en esta sede."
                : estrella.HayEmpate
                    ? $"Empate entre {productos.Length} productos con ₡{estrella.IngresosMaximos:N2} cada uno."
                    : $"{productos[0].Nombre} ({productos[0].Codigo}) con ₡{estrella.IngresosMaximos:N2} en ventas.";
            return Results.Ok(new ProductoEstrellaDto(estrella.HayVentas, estrella.HayEmpate, estrella.IngresosMaximos, productos, mensaje));
        });

        rutas.MapGet("/api/estadisticas/ingresos-por-producto", (ServicioEstadisticas estadisticas) =>
            Results.Ok(MapeadorDtos.Ingresos(estadisticas.ObtenerIngresosPorProducto())));

        rutas.MapGet("/api/estadisticas/peores-pedidos", (string? n, ServicioEstadisticas estadisticas) =>
        {
            int cantidad = LectorParametros.Entero(n, "n", 5, 1, MaximoPeoresPedidos);
            ResultadoPeoresPedidos resultado = estadisticas.ObtenerPeoresPedidos(cantidad);
            RendimientoPedidoDto[] sinTraslado = MapeadorDtos.Rendimientos(resultado.ObtenerSinTraslado());
            string nota = sinTraslado.Length == 0
                ? "Rendimiento = monto (₡) / tiempo de traslado (min); de menor a mayor."
                : $"Rendimiento = monto (₡) / tiempo de traslado (min). {sinTraslado.Length} pedido(s) se entregaron sin traslado " +
                  "(0 min, en la propia sede): su rendimiento no está definido y se listan aparte.";
            return Results.Ok(new PeoresPedidosDto(cantidad, resultado.TotalEvaluados,
                MapeadorDtos.Rendimientos(resultado.ObtenerPeores()), sinTraslado, nota));
        });
    }
}

using ConviTEC.Core.Estadisticas;
using ConviTEC.Web.Api.Dtos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Web.Api.Endpoints;

/// <summary>
/// Estadísticas de TODA la cadena (suma de las ventas de todas las sedes; las de las demás llegan por mensajes):
/// GET /api/estadisticas/global/producto-estrella, /api/estadisticas/global/ingresos-por-producto y
/// /api/estadisticas/global/peores-pedidos (?n=5). Cada respuesta incluye la cobertura: de qué sedes hay datos.
/// </summary>
public static class EndpointsEstadisticasGlobales
{
    public static void Mapear(IEndpointRouteBuilder rutas)
    {
        rutas.MapGet("/api/estadisticas/global/producto-estrella", (ServicioEstadisticasGlobales globales) =>
        {
            ResultadoProductoEstrellaGlobal estrella = globales.ObtenerProductoEstrella();
            IngresoProductoGlobalDto[] productos = MapeadorDtos.IngresosGlobales(estrella.ObtenerProductos());
            CoberturaSede[] cobertura = estrella.ObtenerCobertura();
            string mensaje = !estrella.HayVentas
                ? "Todavía no hay ventas registradas en la cadena."
                : estrella.HayEmpate
                    ? $"Empate entre {productos.Length} productos con ₡{estrella.IngresosMaximos:N2} cada uno."
                    : $"{productos[0].Nombre} ({productos[0].Codigo}) con ₡{estrella.IngresosMaximos:N2} en ventas de la cadena.";
            return Results.Ok(new ProductoEstrellaGlobalDto(estrella.HayVentas, estrella.HayEmpate, estrella.IngresosMaximos, productos,
                mensaje, MapeadorDtos.Cobertura(cobertura), MapeadorDtos.NotaCobertura(cobertura)));
        });

        rutas.MapGet("/api/estadisticas/global/ingresos-por-producto", (ServicioEstadisticasGlobales globales) =>
        {
            ResultadoIngresosGlobales resultado = globales.ObtenerIngresosPorProducto();
            CoberturaSede[] cobertura = resultado.ObtenerCobertura();
            return Results.Ok(new IngresosGlobalesDto(resultado.IngresosTotales, resultado.HayVentas,
                MapeadorDtos.IngresosGlobales(resultado.ObtenerProductos()), MapeadorDtos.Cobertura(cobertura),
                MapeadorDtos.NotaCobertura(cobertura)));
        });

        rutas.MapGet("/api/estadisticas/global/peores-pedidos", (string? n, ServicioEstadisticasGlobales globales) =>
        {
            int cantidad = LectorParametros.Entero(n, "n", 5, 1, EndpointsEstadisticas.MaximoPeoresPedidos);
            ResultadoPeoresPedidosGlobales resultado = globales.ObtenerPeoresPedidos(cantidad);
            RendimientoPedidoGlobalDto[] sinTraslado = MapeadorDtos.RendimientosGlobales(resultado.ObtenerSinTraslado());
            CoberturaSede[] cobertura = resultado.ObtenerCobertura();
            string nota = sinTraslado.Length == 0
                ? "Rendimiento = monto (₡) / tiempo de traslado (min); de menor a mayor, con pedidos de todas las sedes."
                : $"Rendimiento = monto (₡) / tiempo de traslado (min). {sinTraslado.Length} pedido(s) se entregaron sin traslado " +
                  "(0 min, en la propia sede): su rendimiento no está definido y se listan aparte.";
            return Results.Ok(new PeoresPedidosGlobalesDto(cantidad, resultado.TotalEvaluados,
                MapeadorDtos.RendimientosGlobales(resultado.ObtenerPeores()), sinTraslado, nota,
                MapeadorDtos.Cobertura(cobertura), MapeadorDtos.NotaCobertura(cobertura)));
        });
    }
}

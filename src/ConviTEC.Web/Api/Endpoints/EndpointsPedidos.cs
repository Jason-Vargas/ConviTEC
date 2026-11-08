using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Pedidos;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Web.Api.Dtos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Web.Api.Endpoints;

/// <summary>
/// Pedidos: POST /api/pedidos, GET /api/pedidos (?estado=&amp;orden=) y GET /api/pedidos/pendientes.
/// <para>
/// POST responde SIEMPRE un <see cref="ResultadoPedidoDto"/>, con el código según el resultado:
/// 201 aceptado (PendienteEntrega) · 400 datos inválidos (no se creó pedido) · 422 rechazado por reglas de negocio
/// (destino inalcanzable, stock insuficiente, reserva fallida: el pedido queda Cancelado con su motivo).
/// </para>
/// </summary>
public static class EndpointsPedidos
{
    public static void Mapear(IEndpointRouteBuilder rutas)
    {
        rutas.MapPost("/api/pedidos", RegistrarAsync);

        rutas.MapGet("/api/pedidos", (string? estado, string? orden, ServicioEstadisticas estadisticas, ServicioInventario inventario) =>
        {
            Pedido[] pedidos = estadisticas.ObtenerHistorialPedidos(LectorParametros.Estado(estado), LectorParametros.Orden(orden));
            return Results.Ok(MapeadorDtos.Pedidos(pedidos, Nombres(inventario)));
        });

        rutas.MapGet("/api/pedidos/pendientes", (ServicioEstadisticas estadisticas, ServicioInventario inventario) =>
            Results.Ok(MapeadorDtos.Pedidos(estadisticas.ObtenerPedidosPendientes(), Nombres(inventario))));
    }

    private static async Task<IResult> RegistrarAsync(SolicitudPedidoDto? solicitud, ServicioPedidos pedidos,
        ServicioInventario inventario, CancellationToken cancelacion)
    {
        if (solicitud is null)
        {
            throw new SolicitudInvalidaException("Falta el cuerpo de la solicitud: { destino, lineas: [ { codigoProducto, cantidad } ] }.");
        }

        // Las líneas se pasan tal cual (una cantidad ausente cuenta como 0): ServicioPedidos valida y reporta TODOS los errores.
        LineaSolicitudDto[] entrada = solicitud.Lineas ?? Array.Empty<LineaSolicitudDto>();
        var lineas = new LineaSolicitud[entrada.Length];
        for (int i = 0; i < entrada.Length; i++)
        {
            lineas[i] = new LineaSolicitud(entrada[i]?.CodigoProducto, entrada[i]?.Cantidad ?? 0);
        }

        ResultadoRegistroPedido resultado = await pedidos.RegistrarPedidoAsync(lineas, solicitud.Destino ?? string.Empty, cancelacion);

        PedidoDto? pedido = resultado.Pedido is null ? null : MapeadorDtos.Pedido(resultado.Pedido, Nombres(inventario));
        var cuerpo = new ResultadoPedidoDto(resultado.Aceptado, resultado.Mensaje, resultado.ObtenerErrores(),
            resultado.ObtenerAdvertencias(), pedido);

        int estado = resultado.Aceptado
            ? StatusCodes.Status201Created
            : resultado.Pedido is null ? StatusCodes.Status400BadRequest : StatusCodes.Status422UnprocessableEntity;
        return Results.Json(cuerpo, statusCode: estado);
    }

    private static ArbolAVL<string, string> Nombres(ServicioInventario inventario) =>
        MapeadorDtos.IndiceNombres(inventario.ObtenerCatalogoGlobal());
}

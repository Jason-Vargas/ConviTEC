using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Rendimiento de un pedido entregado de cualquier sede (₡/min). ColonesPorMinuto es null si el traslado fue de 0 min.</summary>
public sealed record RendimientoPedidoGlobalDto(string Sede, string IdPedido, string Destino, DateTime FechaEntrega, decimal Monto,
    double TiempoTrasladoMinutos, decimal? ColonesPorMinuto, bool SinTraslado);

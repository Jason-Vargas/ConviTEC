namespace ConviTEC.Web.Api.Dtos;

/// <summary>Resultado de POST /api/pedidos. Pedido es null si la solicitud era inválida (no se creó).</summary>
public sealed record ResultadoPedidoDto(bool Aceptado, string Mensaje, string[] Errores, string[] Advertencias, PedidoDto? Pedido);

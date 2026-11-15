namespace ConviTEC.Web.Api.Dtos;

/// <summary>Línea de un pedido: unidades de un producto que aporta una sede.</summary>
public sealed record LineaPedidoDto(string CodigoProducto, string NombreProducto, int Cantidad, decimal PrecioUnitario, decimal Subtotal, string SedeOrigen);

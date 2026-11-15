namespace ConviTEC.Web.Api.Dtos;

/// <summary>Producto vendido.</summary>
public sealed record LineaVentaDto(string CodigoProducto, string NombreProducto, int Cantidad, decimal PrecioUnitario, decimal Subtotal);

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Producto del inventario local. Disponible = Cantidad - Reservada.</summary>
public sealed record ItemInventarioDto(string Codigo, string Nombre, string Descripcion, string Categoria, decimal Precio, int Cantidad, int Reservada, int Disponible);

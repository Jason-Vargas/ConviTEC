namespace ConviTEC.Web.Api.Dtos;

/// <summary>Ingresos acumulados de un producto.</summary>
public sealed record IngresoProductoDto(string Codigo, string Nombre, int UnidadesVendidas, decimal Ingresos);

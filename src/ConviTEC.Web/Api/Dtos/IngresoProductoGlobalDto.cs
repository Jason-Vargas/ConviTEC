namespace ConviTEC.Web.Api.Dtos;

/// <summary>Ingresos de un producto sumando todas las sedes, con el desglose por sede.</summary>
public sealed record IngresoProductoGlobalDto(string Codigo, string Nombre, int UnidadesVendidas, decimal Ingresos, AporteSedeDto[] PorSede);

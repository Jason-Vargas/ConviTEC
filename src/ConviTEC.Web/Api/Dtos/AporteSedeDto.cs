namespace ConviTEC.Web.Api.Dtos;

/// <summary>Lo que aportó una sede a los ingresos globales de un producto.</summary>
public sealed record AporteSedeDto(string CodigoSede, int UnidadesVendidas, decimal Ingresos);

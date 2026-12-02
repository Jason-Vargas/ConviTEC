namespace ConviTEC.Web.Api.Dtos;

/// <summary>Resultado de POST /api/inventario/agregar.</summary>
public sealed record ResultadoAgregarDto(string Mensaje, bool ProductoNuevo, ItemInventarioDto Item);

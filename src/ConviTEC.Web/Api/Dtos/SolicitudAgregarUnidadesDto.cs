namespace ConviTEC.Web.Api.Dtos;

/// <summary>
/// Cuerpo de POST /api/inventario/agregar.
/// <list type="bullet">
/// <item>Producto ya conocido (en esta sede o en el catálogo global): basta con <see cref="CodigoProducto"/> y
/// <see cref="Unidades"/>.</item>
/// <item>Producto que no existe en ninguna sede: además se exigen <see cref="Nombre"/>, <see cref="Categoria"/> y
/// <see cref="Precio"/> para registrarlo.</item>
/// </list>
/// Todo es opcional en el modelo para poder reportar en español qué falta, en vez de un error de deserialización.
/// </summary>
public sealed class SolicitudAgregarUnidadesDto
{
    public string? CodigoProducto { get; set; }

    public int? Unidades { get; set; }

    public string? Nombre { get; set; }

    public string? Descripcion { get; set; }

    public string? Categoria { get; set; }

    public decimal? Precio { get; set; }
}

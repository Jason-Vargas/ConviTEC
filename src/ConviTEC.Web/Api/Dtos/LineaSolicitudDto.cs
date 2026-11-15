namespace ConviTEC.Web.Api.Dtos;

/// <summary>Producto y cantidad solicitados en un pedido nuevo.</summary>
public sealed class LineaSolicitudDto
{
    public string? CodigoProducto { get; set; }

    public int? Cantidad { get; set; }
}

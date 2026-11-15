namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>
/// Un producto en una actualización de inventario. Incluye los datos del producto para que las demás sedes
/// puedan mostrar nombre y precio aunque no lo vendan localmente.
/// </summary>
public sealed class ExistenciaPublicadaCarga
{
    public string? CodigoProducto { get; set; }

    public string? Nombre { get; set; }

    public string? Descripcion { get; set; }

    public string? Categoria { get; set; }

    public decimal Precio { get; set; }

    /// <summary>Cantidad - CantidadReservada en la sede que publica.</summary>
    public int CantidadDisponible { get; set; }
}

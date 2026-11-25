namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Ingresos acumulados de un producto en las ventas de la sede que publica sus estadísticas.</summary>
public sealed class IngresoProductoPublicadoCarga
{
    public string? CodigoProducto { get; set; }

    public string? NombreProducto { get; set; }

    public int UnidadesVendidas { get; set; }

    /// <summary>Σ cantidad × precio unitario de cada venta (₡).</summary>
    public decimal Ingresos { get; set; }
}

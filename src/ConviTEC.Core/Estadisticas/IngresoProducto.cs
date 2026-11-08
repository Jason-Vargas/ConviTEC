namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Ingresos acumulados de un producto en las ventas de la sede. Inmutable.
/// <see cref="Ingresos"/> es la suma de los subtotales (unidades × precio unitario de CADA venta), así que respeta
/// el precio con que se vendió cada vez aunque el precio del catálogo haya cambiado después.
/// </summary>
public sealed class IngresoProducto
{
    public IngresoProducto(string codigoProducto, string nombreProducto, int unidadesVendidas, decimal ingresos)
    {
        CodigoProducto = codigoProducto;
        NombreProducto = nombreProducto;
        UnidadesVendidas = unidadesVendidas;
        Ingresos = ingresos;
    }

    public string CodigoProducto { get; }

    /// <summary>Nombre con que aparece en la venta más reciente que lo incluye.</summary>
    public string NombreProducto { get; }

    public int UnidadesVendidas { get; }

    /// <summary>Total en colones (₡).</summary>
    public decimal Ingresos { get; }

    public override string ToString() => $"{CodigoProducto} ({NombreProducto}): {UnidadesVendidas} u, ₡{Ingresos:N2}";
}

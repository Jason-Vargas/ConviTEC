namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Ingresos de un producto sumando las ventas de TODAS las sedes con datos, con el desglose de lo que aportó cada una
/// (ordenado por código de sede). Inmutable.
/// </summary>
public sealed class IngresoProductoGlobal
{
    private readonly AporteSede[] _aportes;

    public IngresoProductoGlobal(string codigoProducto, string nombreProducto, int unidadesVendidas, decimal ingresos, AporteSede[] aportes)
    {
        CodigoProducto = codigoProducto;
        NombreProducto = nombreProducto;
        UnidadesVendidas = unidadesVendidas;
        Ingresos = ingresos;
        _aportes = (AporteSede[])aportes.Clone();
    }

    public string CodigoProducto { get; }

    public string NombreProducto { get; }

    public int UnidadesVendidas { get; }

    /// <summary>Total en colones (₡) de todas las sedes.</summary>
    public decimal Ingresos { get; }

    /// <summary>Aporte de cada sede que vendió el producto, por código de sede.</summary>
    public AporteSede[] ObtenerAportes() => (AporteSede[])_aportes.Clone();
}

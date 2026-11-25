namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Ingresos de toda la cadena: total, ranking completo por producto (mayor ingreso primero; empate por código)
/// y la cobertura (qué sedes aportaron datos). Sin ventas → lista vacía y total 0.
/// </summary>
public sealed class ResultadoIngresosGlobales
{
    private readonly IngresoProductoGlobal[] _productos;
    private readonly CoberturaSede[] _cobertura;

    public ResultadoIngresosGlobales(decimal ingresosTotales, IngresoProductoGlobal[] productos, CoberturaSede[] cobertura)
    {
        IngresosTotales = ingresosTotales;
        _productos = (IngresoProductoGlobal[])productos.Clone();
        _cobertura = (CoberturaSede[])cobertura.Clone();
    }

    public decimal IngresosTotales { get; }

    public bool HayVentas => _productos.Length > 0;

    public IngresoProductoGlobal[] ObtenerProductos() => (IngresoProductoGlobal[])_productos.Clone();

    public CoberturaSede[] ObtenerCobertura() => (CoberturaSede[])_cobertura.Clone();
}

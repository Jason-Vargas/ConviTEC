namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Producto (o productos, si hay empate) con más ingresos en TODA la cadena, con el aporte de cada sede y la cobertura.
/// Resultado explícito: sin ventas → <see cref="HayVentas"/> = false; empate → todos los empatados, por código.
/// </summary>
public sealed class ResultadoProductoEstrellaGlobal
{
    private readonly IngresoProductoGlobal[] _productos;
    private readonly CoberturaSede[] _cobertura;

    public ResultadoProductoEstrellaGlobal(IngresoProductoGlobal[] ganadores, CoberturaSede[] cobertura)
    {
        _productos = (IngresoProductoGlobal[])ganadores.Clone();
        _cobertura = (CoberturaSede[])cobertura.Clone();
    }

    public bool HayVentas => _productos.Length > 0;

    public bool HayEmpate => _productos.Length > 1;

    /// <summary>Ingreso del (o de los) producto(s) estrella; 0 si no hay ventas.</summary>
    public decimal IngresosMaximos => HayVentas ? _productos[0].Ingresos : 0m;

    public IngresoProductoGlobal[] ObtenerProductos() => (IngresoProductoGlobal[])_productos.Clone();

    public CoberturaSede[] ObtenerCobertura() => (CoberturaSede[])_cobertura.Clone();
}

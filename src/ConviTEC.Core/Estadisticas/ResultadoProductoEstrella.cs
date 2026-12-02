using System;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Producto (o productos, si hay empate) con mayores ingresos en la sede. Resultado explícito, sin excepciones:
/// <list type="bullet">
/// <item>Sin ventas: <see cref="HayVentas"/> = false y <see cref="ObtenerProductos"/> vacío.</item>
/// <item>Empate: todos los productos con el ingreso máximo, ordenados por código; <see cref="HayEmpate"/> = true.</item>
/// </list>
/// </summary>
public sealed class ResultadoProductoEstrella
{
    private readonly IngresoProducto[] _productos;

    private ResultadoProductoEstrella(IngresoProducto[] productos)
    {
        _productos = productos;
    }

    /// <summary>La sede no tiene ventas registradas.</summary>
    public static ResultadoProductoEstrella SinVentas() => new(Array.Empty<IngresoProducto>());

    /// <summary>Crea el resultado con los productos empatados en el máximo (al menos uno), ya ordenados por código.</summary>
    public static ResultadoProductoEstrella ConGanadores(IngresoProducto[] ganadores)
    {
        ArgumentNullException.ThrowIfNull(ganadores);
        if (ganadores.Length == 0)
        {
            throw new ArgumentException("Debe haber al menos un producto ganador; use SinVentas().", nameof(ganadores));
        }
        var copia = new IngresoProducto[ganadores.Length];
        for (int i = 0; i < ganadores.Length; i++)
        {
            copia[i] = ganadores[i];
        }
        return new ResultadoProductoEstrella(copia);
    }

    public bool HayVentas => _productos.Length > 0;

    /// <summary>Hay dos o más productos con exactamente el mismo ingreso máximo.</summary>
    public bool HayEmpate => _productos.Length > 1;

    /// <summary>Ingreso del (o de los) producto(s) estrella; 0 si no hay ventas.</summary>
    public decimal IngresosMaximos => HayVentas ? _productos[0].Ingresos : 0m;

    /// <summary>El primero por código de los productos estrella; null si no hay ventas.</summary>
    public IngresoProducto? Principal => HayVentas ? _productos[0] : null;

    /// <summary>Copia de los productos estrella (uno o varios si hay empate), ordenados por código.</summary>
    public IngresoProducto[] ObtenerProductos()
    {
        var copia = new IngresoProducto[_productos.Length];
        for (int i = 0; i < _productos.Length; i++)
        {
            copia[i] = _productos[i];
        }
        return copia;
    }
}

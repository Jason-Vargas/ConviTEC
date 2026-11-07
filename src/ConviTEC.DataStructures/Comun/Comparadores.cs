using System;

namespace ConviTEC.DataStructures.Comun;

/// <summary>
/// Fábrica de comparaciones reutilizables para los algoritmos de ordenamiento propios.
/// </summary>
public static class Comparadores
{
    /// <summary>Orden natural ascendente. Los valores nulos se ubican al inicio.</summary>
    public static Comparacion<T> Ascendente<T>() where T : IComparable<T>?
    {
        return CompararNatural;
    }

    /// <summary>Orden natural descendente. Los valores nulos se ubican al final.</summary>
    public static Comparacion<T> Descendente<T>() where T : IComparable<T>?
    {
        return (x, y) => CompararNatural(y, x);
    }

    /// <summary>Invierte el sentido de una comparación existente.</summary>
    public static Comparacion<T> Invertir<T>(Comparacion<T> comparacion)
    {
        ArgumentNullException.ThrowIfNull(comparacion);
        return (x, y) => comparacion(y, x);
    }

    /// <summary>
    /// Compara elementos por una clave extraída de ellos (p. ej. productos por precio).
    /// </summary>
    public static Comparacion<T> PorClave<T, TClave>(Func<T, TClave> selectorClave) where TClave : IComparable<TClave>?
    {
        ArgumentNullException.ThrowIfNull(selectorClave);
        return (x, y) => CompararNatural(selectorClave(x), selectorClave(y));
    }

    /// <summary>
    /// Encadena dos criterios: si el primero considera equivalentes a los elementos, decide el segundo.
    /// </summary>
    public static Comparacion<T> Luego<T>(Comparacion<T> primero, Comparacion<T> segundo)
    {
        ArgumentNullException.ThrowIfNull(primero);
        ArgumentNullException.ThrowIfNull(segundo);
        return (x, y) =>
        {
            int resultado = primero(x, y);
            return resultado != 0 ? resultado : segundo(x, y);
        };
    }

    private static int CompararNatural<T>(T x, T y) where T : IComparable<T>?
    {
        if (x is null)
        {
            return y is null ? 0 : -1;
        }
        if (y is null)
        {
            return 1;
        }
        return x.CompareTo(y);
    }
}

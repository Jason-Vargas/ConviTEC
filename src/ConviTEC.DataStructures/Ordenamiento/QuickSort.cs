using System;
using ConviTEC.DataStructures.Comun;

namespace ConviTEC.DataStructures.Ordenamiento;

/// <summary>
/// Ordenamiento rápido (Quick Sort) en el propio arreglo.
/// <list type="bullet">
/// <item>Pivote: mediana de tres (inicio, medio, fin) para evitar el peor caso con datos ya ordenados.</item>
/// <item>Partición en tres vías (menores / iguales / mayores, "bandera holandesa" de Dijkstra):
/// rinde bien con muchas claves repetidas (p. ej. cantidades de inventario).</item>
/// <item>Tiempo: O(n log n) promedio, O(n²) en el peor caso teórico.</item>
/// <item>Espacio extra: O(log n): siempre se recursa sobre la parte más pequeña y se itera sobre la mayor.</item>
/// <item><b>NO es estable</b>: elementos equivalentes pueden cambiar su orden relativo.</item>
/// </list>
/// </summary>
public static class QuickSort
{
    /// <summary>Ordena el arreglo usando la comparación indicada.</summary>
    public static void Ordenar<T>(T[] arreglo, Comparacion<T> comparar)
    {
        ArgumentNullException.ThrowIfNull(arreglo);
        ArgumentNullException.ThrowIfNull(comparar);

        if (arreglo.Length < 2)
        {
            return;
        }

        OrdenarRango(arreglo, 0, arreglo.Length - 1, comparar);
    }

    /// <summary>Ordena el arreglo de forma ascendente según el orden natural de T.</summary>
    public static void Ordenar<T>(T[] arreglo) where T : IComparable<T>
    {
        Ordenar(arreglo, Comparadores.Ascendente<T>());
    }

    private static void OrdenarRango<T>(T[] arreglo, int inicio, int fin, Comparacion<T> comparar)
    {
        while (inicio < fin)
        {
            T pivote = MedianaDeTres(arreglo, inicio, fin, comparar);

            // Invariante de la partición en tres vías:
            //   [inicio, menores)   < pivote
            //   [menores, actual)  == pivote
            //   [actual, mayores]     sin clasificar
            //   (mayores, fin]      > pivote
            int menores = inicio;
            int actual = inicio;
            int mayores = fin;
            while (actual <= mayores)
            {
                int comparacion = comparar(arreglo[actual], pivote);
                if (comparacion < 0)
                {
                    Intercambiar(arreglo, menores++, actual++);
                }
                else if (comparacion > 0)
                {
                    Intercambiar(arreglo, actual, mayores--);
                }
                else
                {
                    actual++;
                }
            }

            // Recursión sobre la parte más pequeña e iteración sobre la mayor: pila O(log n).
            if (menores - inicio < fin - mayores)
            {
                OrdenarRango(arreglo, inicio, menores - 1, comparar);
                inicio = mayores + 1;
            }
            else
            {
                OrdenarRango(arreglo, mayores + 1, fin, comparar);
                fin = menores - 1;
            }
        }
    }

    /// <summary>Ordena arreglo[inicio], arreglo[medio] y arreglo[fin] entre sí y devuelve el del medio.</summary>
    private static T MedianaDeTres<T>(T[] arreglo, int inicio, int fin, Comparacion<T> comparar)
    {
        int medio = inicio + (fin - inicio) / 2;
        if (comparar(arreglo[medio], arreglo[inicio]) < 0)
        {
            Intercambiar(arreglo, medio, inicio);
        }
        if (comparar(arreglo[fin], arreglo[inicio]) < 0)
        {
            Intercambiar(arreglo, fin, inicio);
        }
        if (comparar(arreglo[fin], arreglo[medio]) < 0)
        {
            Intercambiar(arreglo, fin, medio);
        }
        return arreglo[medio];
    }

    private static void Intercambiar<T>(T[] arreglo, int i, int j)
    {
        if (i == j)
        {
            return;
        }
        T temporal = arreglo[i];
        arreglo[i] = arreglo[j];
        arreglo[j] = temporal;
    }
}

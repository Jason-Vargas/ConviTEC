using System;
using ConviTEC.DataStructures.Comun;

namespace ConviTEC.DataStructures.Ordenamiento;

/// <summary>
/// Ordenamiento por mezcla (Merge Sort) sobre arreglos, en el propio arreglo con un buffer auxiliar.
/// <list type="bullet">
/// <item>Tiempo: O(n log n) en el mejor, promedio y peor caso.</item>
/// <item>Espacio extra: O(n) (buffer auxiliar) + O(log n) de recursión.</item>
/// <item><b>Estable:</b> los elementos equivalentes conservan su orden relativo original
/// (importante p. ej. para ordenar por precio manteniendo el orden previo por nombre).</item>
/// </list>
/// </summary>
public static class MergeSort
{
    /// <summary>Ordena el arreglo usando la comparación indicada.</summary>
    public static void Ordenar<T>(T[] arreglo, Comparacion<T> comparar)
    {
        ArgumentNullException.ThrowIfNull(arreglo);
        ArgumentNullException.ThrowIfNull(comparar);

        if (arreglo.Length < 2)
        {
            return; // Vacío o de un elemento: ya está ordenado.
        }

        var auxiliar = new T[arreglo.Length];
        OrdenarRango(arreglo, auxiliar, 0, arreglo.Length - 1, comparar);
    }

    /// <summary>Ordena el arreglo de forma ascendente según el orden natural de T.</summary>
    public static void Ordenar<T>(T[] arreglo) where T : IComparable<T>
    {
        Ordenar(arreglo, Comparadores.Ascendente<T>());
    }

    private static void OrdenarRango<T>(T[] arreglo, T[] auxiliar, int inicio, int fin, Comparacion<T> comparar)
    {
        if (inicio >= fin)
        {
            return;
        }

        int medio = inicio + (fin - inicio) / 2;
        OrdenarRango(arreglo, auxiliar, inicio, medio, comparar);
        OrdenarRango(arreglo, auxiliar, medio + 1, fin, comparar);

        // Optimización: si las dos mitades ya están en orden, no hace falta mezclar.
        if (comparar(arreglo[medio], arreglo[medio + 1]) <= 0)
        {
            return;
        }

        Mezclar(arreglo, auxiliar, inicio, medio, fin, comparar);
    }

    private static void Mezclar<T>(T[] arreglo, T[] auxiliar, int inicio, int medio, int fin, Comparacion<T> comparar)
    {
        for (int k = inicio; k <= fin; k++)
        {
            auxiliar[k] = arreglo[k];
        }

        int izquierda = inicio;
        int derecha = medio + 1;
        for (int k = inicio; k <= fin; k++)
        {
            if (izquierda > medio)
            {
                arreglo[k] = auxiliar[derecha++];
            }
            else if (derecha > fin)
            {
                arreglo[k] = auxiliar[izquierda++];
            }
            else if (comparar(auxiliar[derecha], auxiliar[izquierda]) < 0)
            {
                // Solo se toma de la derecha si es ESTRICTAMENTE menor: esto garantiza la estabilidad.
                arreglo[k] = auxiliar[derecha++];
            }
            else
            {
                arreglo[k] = auxiliar[izquierda++];
            }
        }
    }
}

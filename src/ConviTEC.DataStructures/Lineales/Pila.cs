using System.Diagnostics.CodeAnalysis;
using ConviTEC.DataStructures.Comun;

namespace ConviTEC.DataStructures.Lineales;

/// <summary>
/// Pila LIFO enlazada (último en entrar, primero en salir). Útil para deshacer operaciones
/// y recorridos iterativos (p. ej. in-orden del AVL). Todas las operaciones principales son O(1).
/// </summary>
public sealed class Pila<T>
{
    private const string NombreEstructura = "Pila";

    private NodoEnlazado<T>? _cima;
    private int _conteo;

    /// <summary>Cantidad de elementos en la pila.</summary>
    public int Conteo => _conteo;

    /// <summary>Indica si la pila no tiene elementos.</summary>
    public bool EstaVacia => _conteo == 0;

    /// <summary>Coloca un elemento en la cima.</summary>
    public void Apilar(T valor)
    {
        _cima = new NodoEnlazado<T>(valor) { Siguiente = _cima };
        _conteo++;
    }

    /// <summary>Extrae y devuelve la cima. Lanza <see cref="EstructuraVaciaException"/> si está vacía.</summary>
    public T Desapilar()
    {
        if (!IntentarDesapilar(out T? valor))
        {
            throw new EstructuraVaciaException(NombreEstructura);
        }
        return valor;
    }

    /// <summary>Intenta extraer la cima; devuelve false si la pila está vacía.</summary>
    public bool IntentarDesapilar([MaybeNullWhen(false)] out T valor)
    {
        if (_cima is null)
        {
            valor = default;
            return false;
        }

        NodoEnlazado<T> extraido = _cima;
        _cima = extraido.Siguiente;
        extraido.Siguiente = null;
        _conteo--;
        valor = extraido.Valor;
        return true;
    }

    /// <summary>Devuelve (sin extraer) la cima. Lanza <see cref="EstructuraVaciaException"/> si está vacía.</summary>
    public T Cima()
    {
        if (_cima is null)
        {
            throw new EstructuraVaciaException(NombreEstructura);
        }
        return _cima.Valor;
    }

    /// <summary>Intenta consultar la cima sin extraerla; devuelve false si la pila está vacía.</summary>
    public bool IntentarVerCima([MaybeNullWhen(false)] out T valor)
    {
        if (_cima is null)
        {
            valor = default;
            return false;
        }
        valor = _cima.Valor;
        return true;
    }

    /// <summary>Elimina todos los elementos.</summary>
    public void Limpiar()
    {
        _cima = null;
        _conteo = 0;
    }

    /// <summary>Copia los elementos a un arreglo desde la cima hacia el fondo.</summary>
    public T[] ToArray()
    {
        var arreglo = new T[_conteo];
        int indice = 0;
        for (NodoEnlazado<T>? actual = _cima; actual is not null; actual = actual.Siguiente)
        {
            arreglo[indice++] = actual.Valor;
        }
        return arreglo;
    }
}

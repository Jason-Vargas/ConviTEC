using System.Diagnostics.CodeAnalysis;
using ConviTEC.DataStructures.Comun;

namespace ConviTEC.DataStructures.Lineales;

/// <summary>
/// Cola FIFO enlazada (primero en entrar, primero en salir). Todas las operaciones principales son O(1).
/// </summary>
public sealed class Cola<T>
{
    private const string NombreEstructura = "Cola";

    private NodoEnlazado<T>? _frente;
    private NodoEnlazado<T>? _final;
    private int _conteo;

    /// <summary>Cantidad de elementos en la cola.</summary>
    public int Conteo => _conteo;

    /// <summary>Indica si la cola no tiene elementos.</summary>
    public bool EstaVacia => _conteo == 0;

    /// <summary>Agrega un elemento al final de la cola.</summary>
    public void Encolar(T valor)
    {
        var nuevo = new NodoEnlazado<T>(valor);
        if (_final is null)
        {
            _frente = nuevo;
        }
        else
        {
            _final.Siguiente = nuevo;
        }
        _final = nuevo;
        _conteo++;
    }

    /// <summary>Extrae y devuelve el elemento del frente. Lanza <see cref="EstructuraVaciaException"/> si está vacía.</summary>
    public T Desencolar()
    {
        if (!IntentarDesencolar(out T? valor))
        {
            throw new EstructuraVaciaException(NombreEstructura);
        }
        return valor;
    }

    /// <summary>Intenta extraer el elemento del frente; devuelve false si la cola está vacía.</summary>
    public bool IntentarDesencolar([MaybeNullWhen(false)] out T valor)
    {
        if (_frente is null)
        {
            valor = default;
            return false;
        }

        NodoEnlazado<T> extraido = _frente;
        _frente = extraido.Siguiente;
        if (_frente is null)
        {
            _final = null;
        }
        extraido.Siguiente = null;
        _conteo--;
        valor = extraido.Valor;
        return true;
    }

    /// <summary>Devuelve (sin extraer) el elemento del frente. Lanza <see cref="EstructuraVaciaException"/> si está vacía.</summary>
    public T Frente()
    {
        if (_frente is null)
        {
            throw new EstructuraVaciaException(NombreEstructura);
        }
        return _frente.Valor;
    }

    /// <summary>Intenta consultar el frente sin extraerlo; devuelve false si la cola está vacía.</summary>
    public bool IntentarVerFrente([MaybeNullWhen(false)] out T valor)
    {
        if (_frente is null)
        {
            valor = default;
            return false;
        }
        valor = _frente.Valor;
        return true;
    }

    /// <summary>Elimina todos los elementos.</summary>
    public void Limpiar()
    {
        _frente = null;
        _final = null;
        _conteo = 0;
    }

    /// <summary>Copia los elementos a un arreglo en orden de salida (frente primero).</summary>
    public T[] ToArray()
    {
        var arreglo = new T[_conteo];
        int indice = 0;
        for (NodoEnlazado<T>? actual = _frente; actual is not null; actual = actual.Siguiente)
        {
            arreglo[indice++] = actual.Valor;
        }
        return arreglo;
    }
}

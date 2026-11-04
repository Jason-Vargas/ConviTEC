using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ConviTEC.DataStructures.Comun;

namespace ConviTEC.DataStructures.Lineales;

/// <summary>
/// Lista simplemente enlazada genérica con referencia a la cabeza y a la cola.
/// <para>
/// Complejidades: AgregarAlFinal / AgregarAlInicio O(1); Obtener, Insertar, EliminarEn y búsquedas O(n).
/// </para>
/// Implementa <see cref="IEnumerable{T}"/> manualmente (con <c>yield</c>) solo para poder usar <c>foreach</c>;
/// LINQ sigue prohibido y bloqueado por el analizador.
/// </summary>
public sealed class ListaEnlazada<T> : IEnumerable<T>
{
    private const string NombreEstructura = "ListaEnlazada";

    private NodoEnlazado<T>? _cabeza;
    private NodoEnlazado<T>? _cola;
    private int _conteo;

    // Se incrementa con cada cambio estructural para detectar modificaciones durante un recorrido.
    private int _version;

    /// <summary>Cantidad de elementos almacenados.</summary>
    public int Conteo => _conteo;

    /// <summary>Indica si la lista no tiene elementos.</summary>
    public bool EstaVacia => _conteo == 0;

    /// <summary>Acceso por índice (O(n)). Lanza ArgumentOutOfRangeException si el índice es inválido.</summary>
    public T this[int indice]
    {
        get => Obtener(indice);
        set
        {
            ValidarIndiceExistente(indice);
            ObtenerNodo(indice).Valor = value;
        }
    }

    /// <summary>Agrega un elemento al final de la lista. O(1).</summary>
    public void AgregarAlFinal(T valor)
    {
        var nuevo = new NodoEnlazado<T>(valor);
        if (_cola is null)
        {
            _cabeza = nuevo;
        }
        else
        {
            _cola.Siguiente = nuevo;
        }
        _cola = nuevo;
        _conteo++;
        _version++;
    }

    /// <summary>Agrega un elemento al inicio de la lista. O(1).</summary>
    public void AgregarAlInicio(T valor)
    {
        var nuevo = new NodoEnlazado<T>(valor) { Siguiente = _cabeza };
        _cabeza = nuevo;
        if (_cola is null)
        {
            _cola = nuevo;
        }
        _conteo++;
        _version++;
    }

    /// <summary>
    /// Inserta un elemento en la posición indicada, desplazando los siguientes.
    /// Índices válidos: 0..Conteo (Conteo equivale a agregar al final).
    /// </summary>
    public void Insertar(int indice, T valor)
    {
        if (indice < 0 || indice > _conteo)
        {
            throw new ArgumentOutOfRangeException(nameof(indice), indice,
                $"El índice de inserción {indice} es inválido; debe estar entre 0 y {_conteo}.");
        }

        if (indice == 0)
        {
            AgregarAlInicio(valor);
            return;
        }
        if (indice == _conteo)
        {
            AgregarAlFinal(valor);
            return;
        }

        NodoEnlazado<T> anterior = ObtenerNodo(indice - 1);
        anterior.Siguiente = new NodoEnlazado<T>(valor) { Siguiente = anterior.Siguiente };
        _conteo++;
        _version++;
    }

    /// <summary>Devuelve el elemento en la posición indicada. Lanza ArgumentOutOfRangeException si no existe.</summary>
    public T Obtener(int indice)
    {
        ValidarIndiceExistente(indice);
        return ObtenerNodo(indice).Valor;
    }

    /// <summary>Elimina y devuelve el elemento en la posición indicada.</summary>
    public T EliminarEn(int indice)
    {
        ValidarIndiceExistente(indice);

        NodoEnlazado<T>? anterior = indice == 0 ? null : ObtenerNodo(indice - 1);
        NodoEnlazado<T> actual = anterior is null ? _cabeza! : anterior.Siguiente!;
        Desenlazar(anterior, actual);
        return actual.Valor;
    }

    /// <summary>
    /// Elimina la primera aparición de <paramref name="valor"/> (igualdad por Equals).
    /// Devuelve false si el elemento no existe.
    /// </summary>
    public bool Eliminar(T valor)
    {
        EqualityComparer<T> igualdad = EqualityComparer<T>.Default;
        return EliminarPrimero(elemento => igualdad.Equals(elemento, valor));
    }

    /// <summary>Elimina el primer elemento que cumple la condición. Devuelve false si ninguno la cumple.</summary>
    public bool EliminarPrimero(Predicado<T> condicion)
    {
        ArgumentNullException.ThrowIfNull(condicion);

        NodoEnlazado<T>? anterior = null;
        NodoEnlazado<T>? actual = _cabeza;
        while (actual is not null)
        {
            if (condicion(actual.Valor))
            {
                Desenlazar(anterior, actual);
                return true;
            }
            anterior = actual;
            actual = actual.Siguiente;
        }
        return false;
    }

    /// <summary>Elimina todos los elementos que cumplen la condición y devuelve cuántos se eliminaron.</summary>
    public int EliminarTodos(Predicado<T> condicion)
    {
        ArgumentNullException.ThrowIfNull(condicion);

        int eliminados = 0;
        NodoEnlazado<T>? anterior = null;
        NodoEnlazado<T>? actual = _cabeza;
        while (actual is not null)
        {
            NodoEnlazado<T>? siguiente = actual.Siguiente;
            if (condicion(actual.Valor))
            {
                Desenlazar(anterior, actual);
                eliminados++;
            }
            else
            {
                anterior = actual;
            }
            actual = siguiente;
        }
        return eliminados;
    }

    /// <summary>Devuelve el índice del primer elemento que cumple la condición, o -1 si no existe.</summary>
    public int IndiceDe(Predicado<T> condicion)
    {
        ArgumentNullException.ThrowIfNull(condicion);

        int indice = 0;
        for (NodoEnlazado<T>? actual = _cabeza; actual is not null; actual = actual.Siguiente)
        {
            if (condicion(actual.Valor))
            {
                return indice;
            }
            indice++;
        }
        return -1;
    }

    /// <summary>Indica si algún elemento cumple la condición.</summary>
    public bool Contiene(Predicado<T> condicion) => IndiceDe(condicion) >= 0;

    /// <summary>
    /// Busca el primer elemento que cumple la condición sin lanzar excepciones.
    /// Devuelve false (y <paramref name="resultado"/> con valor por defecto) si no existe.
    /// </summary>
    public bool IntentarBuscar(Predicado<T> condicion, [MaybeNullWhen(false)] out T resultado)
    {
        ArgumentNullException.ThrowIfNull(condicion);

        for (NodoEnlazado<T>? actual = _cabeza; actual is not null; actual = actual.Siguiente)
        {
            if (condicion(actual.Valor))
            {
                resultado = actual.Valor;
                return true;
            }
        }
        resultado = default;
        return false;
    }

    /// <summary>
    /// Devuelve el primer elemento que cumple la condición.
    /// Lanza <see cref="ElementoNoEncontradoException"/> si ninguno la cumple.
    /// </summary>
    public T Buscar(Predicado<T> condicion)
    {
        if (IntentarBuscar(condicion, out T? resultado))
        {
            return resultado;
        }
        throw new ElementoNoEncontradoException("Ningún elemento de la lista cumple la condición de búsqueda.");
    }

    /// <summary>Devuelve una nueva lista con todos los elementos que cumplen la condición (en el mismo orden).</summary>
    public ListaEnlazada<T> BuscarTodos(Predicado<T> condicion)
    {
        ArgumentNullException.ThrowIfNull(condicion);

        var encontrados = new ListaEnlazada<T>();
        for (NodoEnlazado<T>? actual = _cabeza; actual is not null; actual = actual.Siguiente)
        {
            if (condicion(actual.Valor))
            {
                encontrados.AgregarAlFinal(actual.Valor);
            }
        }
        return encontrados;
    }

    /// <summary>Elimina todos los elementos.</summary>
    public void Limpiar()
    {
        _cabeza = null;
        _cola = null;
        _conteo = 0;
        _version++;
    }

    /// <summary>Copia los elementos a un arreglo nuevo, en orden. Lista vacía produce un arreglo vacío.</summary>
    public T[] ToArray()
    {
        var arreglo = new T[_conteo];
        int indice = 0;
        for (NodoEnlazado<T>? actual = _cabeza; actual is not null; actual = actual.Siguiente)
        {
            arreglo[indice++] = actual.Valor;
        }
        return arreglo;
    }

    /// <summary>
    /// Recorrido secuencial para <c>foreach</c>. Lanza InvalidOperationException si la lista
    /// se modifica estructuralmente durante el recorrido.
    /// </summary>
    public IEnumerator<T> GetEnumerator()
    {
        int versionInicial = _version;
        NodoEnlazado<T>? actual = _cabeza;
        while (actual is not null)
        {
            yield return actual.Valor;
            if (versionInicial != _version)
            {
                throw new InvalidOperationException("La lista fue modificada durante el recorrido.");
            }
            actual = actual.Siguiente;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private NodoEnlazado<T> ObtenerNodo(int indice)
    {
        // Precondición: el índice ya fue validado.
        NodoEnlazado<T> actual = _cabeza!;
        for (int i = 0; i < indice; i++)
        {
            actual = actual.Siguiente!;
        }
        return actual;
    }

    private void Desenlazar(NodoEnlazado<T>? anterior, NodoEnlazado<T> actual)
    {
        if (anterior is null)
        {
            _cabeza = actual.Siguiente;
        }
        else
        {
            anterior.Siguiente = actual.Siguiente;
        }

        if (ReferenceEquals(actual, _cola))
        {
            _cola = anterior;
        }

        actual.Siguiente = null;
        _conteo--;
        _version++;
    }

    private void ValidarIndiceExistente(int indice)
    {
        if (_conteo == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(indice), indice,
                $"La {NombreEstructura} está vacía; no existe ningún índice válido.");
        }
        if (indice < 0 || indice >= _conteo)
        {
            throw new ArgumentOutOfRangeException(nameof(indice), indice,
                $"El índice {indice} está fuera del rango válido [0, {_conteo - 1}].");
        }
    }
}

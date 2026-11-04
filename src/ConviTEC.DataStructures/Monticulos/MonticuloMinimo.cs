using System;
using System.Diagnostics.CodeAnalysis;
using ConviTEC.DataStructures.Comun;

namespace ConviTEC.DataStructures.Monticulos;

/// <summary>
/// Montículo binario mínimo (min-heap) sobre un arreglo que crece dinámicamente.
/// Cada elemento tiene una prioridad numérica: el de MENOR prioridad sale primero.
/// <para>
/// Complejidades: Insertar O(log n) (amortizado por el crecimiento), ExtraerMinimo O(log n), VerMinimo O(1).
/// </para>
/// Pensado para Dijkstra: se puede insertar el mismo vértice varias veces con prioridades
/// distintas y descartar las entradas obsoletas al extraerlas ("eliminación perezosa").
/// No garantiza orden entre elementos con la misma prioridad.
/// </summary>
public sealed class MonticuloMinimo<T>
{
    private const string NombreEstructura = "MonticuloMinimo";
    private const int CapacidadPorDefecto = 16;

    private struct Entrada
    {
        public T Valor;
        public double Prioridad;
    }

    // Representación implícita: hijos de i en 2i+1 y 2i+2; padre de i en (i-1)/2.
    private Entrada[] _entradas;
    private int _conteo;

    public MonticuloMinimo() : this(CapacidadPorDefecto)
    {
    }

    /// <summary>Crea el montículo con una capacidad inicial (debe ser mayor que cero).</summary>
    public MonticuloMinimo(int capacidadInicial)
    {
        if (capacidadInicial <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacidadInicial), capacidadInicial,
                "La capacidad inicial debe ser mayor que cero.");
        }
        _entradas = new Entrada[capacidadInicial];
    }

    /// <summary>Cantidad de elementos en el montículo.</summary>
    public int Conteo => _conteo;

    /// <summary>Indica si el montículo no tiene elementos.</summary>
    public bool EstaVacio => _conteo == 0;

    /// <summary>Tamaño actual del arreglo interno (crece al doble cuando se llena).</summary>
    public int Capacidad => _entradas.Length;

    /// <summary>
    /// Inserta un elemento con la prioridad indicada. Se rechaza NaN porque no es comparable.
    /// Se permiten prioridades repetidas y +Infinito.
    /// </summary>
    public void Insertar(T valor, double prioridad)
    {
        if (double.IsNaN(prioridad))
        {
            throw new ArgumentException("La prioridad no puede ser NaN.", nameof(prioridad));
        }

        if (_conteo == _entradas.Length)
        {
            Crecer();
        }

        _entradas[_conteo] = new Entrada { Valor = valor, Prioridad = prioridad };
        Subir(_conteo);
        _conteo++;
    }

    /// <summary>Extrae el elemento de menor prioridad. Lanza <see cref="EstructuraVaciaException"/> si está vacío.</summary>
    public T ExtraerMinimo() => ExtraerMinimo(out _);

    /// <summary>Extrae el elemento de menor prioridad y devuelve también su prioridad.</summary>
    public T ExtraerMinimo(out double prioridad)
    {
        if (!IntentarExtraerMinimo(out T? valor, out prioridad))
        {
            throw new EstructuraVaciaException(NombreEstructura);
        }
        return valor;
    }

    /// <summary>Intenta extraer el mínimo; devuelve false si el montículo está vacío.</summary>
    public bool IntentarExtraerMinimo([MaybeNullWhen(false)] out T valor, out double prioridad)
    {
        if (_conteo == 0)
        {
            valor = default;
            prioridad = double.NaN;
            return false;
        }

        valor = _entradas[0].Valor;
        prioridad = _entradas[0].Prioridad;

        _conteo--;
        _entradas[0] = _entradas[_conteo];
        _entradas[_conteo] = default; // Libera la referencia para el recolector de basura.
        if (_conteo > 0)
        {
            Bajar(0);
        }
        return true;
    }

    /// <summary>Consulta (sin extraer) el elemento de menor prioridad. Lanza excepción si está vacío.</summary>
    public T VerMinimo()
    {
        if (_conteo == 0)
        {
            throw new EstructuraVaciaException(NombreEstructura);
        }
        return _entradas[0].Valor;
    }

    /// <summary>Consulta la prioridad mínima. Lanza excepción si está vacío.</summary>
    public double PrioridadMinima()
    {
        if (_conteo == 0)
        {
            throw new EstructuraVaciaException(NombreEstructura);
        }
        return _entradas[0].Prioridad;
    }

    /// <summary>Elimina todos los elementos (conserva la capacidad).</summary>
    public void Limpiar()
    {
        for (int i = 0; i < _conteo; i++)
        {
            _entradas[i] = default;
        }
        _conteo = 0;
    }

    /// <summary>Verifica la propiedad de montículo: cada padre ≤ sus hijos. Uso exclusivo de pruebas.</summary>
    internal bool VerificarInvariantes()
    {
        for (int i = 1; i < _conteo; i++)
        {
            if (_entradas[(i - 1) / 2].Prioridad > _entradas[i].Prioridad)
            {
                return false;
            }
        }
        return true;
    }

    private void Subir(int indice)
    {
        Entrada elemento = _entradas[indice];
        while (indice > 0)
        {
            int padre = (indice - 1) / 2;
            if (_entradas[padre].Prioridad <= elemento.Prioridad)
            {
                break;
            }
            _entradas[indice] = _entradas[padre];
            indice = padre;
        }
        _entradas[indice] = elemento;
    }

    private void Bajar(int indice)
    {
        Entrada elemento = _entradas[indice];
        while (true)
        {
            int izquierdo = 2 * indice + 1;
            if (izquierdo >= _conteo)
            {
                break;
            }

            int menor = izquierdo;
            int derecho = izquierdo + 1;
            if (derecho < _conteo && _entradas[derecho].Prioridad < _entradas[izquierdo].Prioridad)
            {
                menor = derecho;
            }

            if (elemento.Prioridad <= _entradas[menor].Prioridad)
            {
                break;
            }
            _entradas[indice] = _entradas[menor];
            indice = menor;
        }
        _entradas[indice] = elemento;
    }

    private void Crecer()
    {
        var nuevas = new Entrada[_entradas.Length * 2];
        for (int i = 0; i < _conteo; i++)
        {
            nuevas[i] = _entradas[i];
        }
        _entradas = nuevas;
    }
}

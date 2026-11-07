using System;
using System.Diagnostics.CodeAnalysis;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Red;
using ConviTEC.Domain.Sedes;

namespace ConviTEC.Core.Red;

/// <summary>
/// Red de distribución: grafo NO dirigido y ponderado (peso = minutos de viaje) representado con una
/// MATRIZ DE ADYACENCIA <c>int[,]</c>.
/// <list type="bullet">
/// <item><c>matriz[i, j] == SinArista</c> indica que no hay ruta directa entre i y j.</item>
/// <item>La diagonal vale 0 (estar en el mismo lugar no cuesta tiempo).</item>
/// <item>Al ser no dirigido, la matriz es simétrica: <c>matriz[i, j] == matriz[j, i]</c>.</item>
/// </list>
/// Los nombres de vértice se mapean a su índice con un <see cref="ArbolAVL{TClave,TValor}"/> propio
/// (búsqueda O(log V)); la comparación de nombres ignora mayúsculas y espacios en los extremos
/// ("san josé" encuentra "San José"). La matriz crece al doble cuando se llena.
/// </summary>
public sealed class GrafoDistribucion
{
    /// <summary>Valor que representa "sin arista" / infinito en la matriz y en las distancias de Dijkstra.</summary>
    public const int SinArista = int.MaxValue;

    private const int CapacidadInicial = 8;

    private readonly ArbolAVL<string, int> _indicePorNombre = new();   // nombre normalizado → índice
    private readonly ArbolAVL<string, Ruta> _rutasPorId = new();
    private readonly ArbolAVL<string, Sede> _sedesPorCodigo = new();

    private string[] _nombres = new string[CapacidadInicial];          // índice → nombre tal como se registró
    private Sede?[] _sedePorVertice = new Sede?[CapacidadInicial];      // índice → sede ubicada ahí (si hay)
    private int[,] _matriz = CrearMatriz(CapacidadInicial);
    private int _cantidadVertices;

    public int CantidadVertices => _cantidadVertices;

    public int CantidadRutas => _rutasPorId.Conteo;

    public int CantidadSedes => _sedesPorCodigo.Conteo;

    // =====================================================================
    // Construcción
    // =====================================================================

    /// <summary>Agrega un vértice si no existe y devuelve su índice (si ya existía, devuelve el existente).</summary>
    public int AgregarVertice(string nombre)
    {
        string clave = Normalizar(nombre, nameof(nombre));
        if (_indicePorNombre.IntentarBuscar(clave, out int existente))
        {
            return existente;
        }

        AsegurarCapacidad(_cantidadVertices + 1);
        int indice = _cantidadVertices;
        _nombres[indice] = nombre.Trim();
        _matriz[indice, indice] = 0;
        _indicePorNombre.Insertar(clave, indice);
        _cantidadVertices++;
        return indice;
    }

    /// <summary>
    /// Agrega una ruta (arista no dirigida). Crea los vértices que no existan.
    /// Lanza <see cref="ClaveDuplicadaException"/> si el Id ya existe y ArgumentException si ya hay una ruta
    /// entre esos dos vértices (en cualquier sentido). Tiempos inválidos y extremos vacíos los rechaza <see cref="Ruta"/>.
    /// </summary>
    public void AgregarRuta(Ruta ruta)
    {
        ArgumentNullException.ThrowIfNull(ruta);
        if (_rutasPorId.ContieneClave(ruta.Id))
        {
            throw new ClaveDuplicadaException(ruta.Id);
        }

        // Se verifica el duplicado ANTES de crear vértices para no dejar la red a medio modificar.
        if (IntentarObtenerIndice(ruta.Origen, out int i) && IntentarObtenerIndice(ruta.Destino, out int j) &&
            _matriz[i, j] != SinArista)
        {
            throw new ArgumentException(
                $"La ruta {ruta.Id} duplica una conexión existente entre '{_nombres[i]}' y '{_nombres[j]}'.", nameof(ruta));
        }

        int origen = AgregarVertice(ruta.Origen);
        int destino = AgregarVertice(ruta.Destino);
        _matriz[origen, destino] = ruta.TiempoMinutos;
        _matriz[destino, origen] = ruta.TiempoMinutos; // No dirigido: matriz simétrica.
        _rutasPorId.Insertar(ruta.Id, ruta);
    }

    /// <summary>
    /// Marca el vértice <see cref="Sede.UbicacionNodo"/> como sede. Si el vértice no existe se agrega aislado
    /// (la sede existe pero no tiene rutas: nada le será alcanzable). Rechaza códigos repetidos y dos sedes en el mismo vértice.
    /// </summary>
    public void RegistrarSede(Sede sede)
    {
        ArgumentNullException.ThrowIfNull(sede);
        if (_sedesPorCodigo.ContieneClave(sede.Codigo))
        {
            throw new ClaveDuplicadaException(sede.Codigo);
        }
        if (IntentarObtenerIndice(sede.UbicacionNodo, out int existente) && _sedePorVertice[existente] is not null)
        {
            throw new ArgumentException(
                $"El vértice '{_nombres[existente]}' ya tiene la sede {_sedePorVertice[existente]!.Codigo}.", nameof(sede));
        }

        int indice = AgregarVertice(sede.UbicacionNodo);
        _sedePorVertice[indice] = sede;
        _sedesPorCodigo.Insertar(sede.Codigo, sede);
    }

    // =====================================================================
    // Consultas
    // =====================================================================

    public bool ContieneVertice(string nombre) => IntentarObtenerIndice(nombre, out _);

    /// <summary>Nombre del vértice tal como se registró (p. ej. "san josé" → "San José").</summary>
    public string ObtenerNombreCanonico(string nombre) => _nombres[ObtenerIndice(nombre)];

    /// <summary>Vértices en orden de registro (el índice de cada uno en la matriz).</summary>
    public string[] ObtenerVertices()
    {
        var vertices = new string[_cantidadVertices];
        for (int i = 0; i < _cantidadVertices; i++)
        {
            vertices[i] = _nombres[i];
        }
        return vertices;
    }

    /// <summary>Rutas ordenadas por Id.</summary>
    public Ruta[] ObtenerRutas() => _rutasPorId.ValoresInOrden();

    /// <summary>Tiempo de la ruta directa entre dos vértices, o null si no hay ruta directa.</summary>
    public int? TiempoDirecto(string origen, string destino)
    {
        int peso = _matriz[ObtenerIndice(origen), ObtenerIndice(destino)];
        return peso == SinArista ? null : peso;
    }

    /// <summary>Vértices conectados directamente con el indicado (sin incluirse a sí mismo).</summary>
    public string[] ObtenerVecinos(string nombre)
    {
        int indice = ObtenerIndice(nombre);
        var vecinos = new ListaEnlazada<string>();
        for (int j = 0; j < _cantidadVertices; j++)
        {
            if (j != indice && _matriz[indice, j] != SinArista)
            {
                vecinos.AgregarAlFinal(_nombres[j]);
            }
        }
        return vecinos.ToArray();
    }

    /// <summary>Copia de la matriz de adyacencia (V × V), con el orden de <see cref="ObtenerVertices"/>.</summary>
    public int[,] ObtenerMatrizAdyacencia()
    {
        var copia = new int[_cantidadVertices, _cantidadVertices];
        for (int i = 0; i < _cantidadVertices; i++)
        {
            for (int j = 0; j < _cantidadVertices; j++)
            {
                copia[i, j] = _matriz[i, j];
            }
        }
        return copia;
    }

    public bool EsSede(string nombreVertice) => _sedePorVertice[ObtenerIndice(nombreVertice)] is not null;

    public bool IntentarObtenerSedeEnVertice(string nombreVertice, [MaybeNullWhen(false)] out Sede sede)
    {
        sede = _sedePorVertice[ObtenerIndice(nombreVertice)];
        return sede is not null;
    }

    public bool IntentarObtenerSede(string codigoSede, [MaybeNullWhen(false)] out Sede sede)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }
        return _sedesPorCodigo.IntentarBuscar(codigoSede.Trim().ToUpperInvariant(), out sede);
    }

    /// <summary>Lanza <see cref="ElementoNoEncontradoException"/> si la sede no está registrada en la red.</summary>
    public Sede ObtenerSede(string codigoSede)
    {
        if (IntentarObtenerSede(codigoSede, out Sede? sede))
        {
            return sede;
        }
        throw new ElementoNoEncontradoException($"La sede '{codigoSede}' no está registrada en la red.");
    }

    /// <summary>Sedes ordenadas por código.</summary>
    public Sede[] ObtenerSedes() => _sedesPorCodigo.ValoresInOrden();

    /// <summary>
    /// Indica si existe algún camino entre dos vértices. Recorrido en anchura (BFS) con la <see cref="Cola{T}"/>
    /// propia: O(V²) con matriz. Se usa para aceptar o rechazar pedidos (p. ej. desde Liberia solo se alcanza Cañas).
    /// Lanza <see cref="ElementoNoEncontradoException"/> si algún vértice no existe en la red.
    /// </summary>
    public bool EsAlcanzable(string origen, string destino)
    {
        int inicio = ObtenerIndice(origen);
        int objetivo = ObtenerIndice(destino);
        return inicio == objetivo || RecorrerEnAnchura(inicio)[objetivo];
    }

    /// <summary>
    /// Vértices alcanzables desde <paramref name="origen"/> (su componente conexa), incluido él mismo,
    /// en orden de registro. Sirve para explicar un rechazo: "Liberia solo puede entregar en: Liberia, Cañas".
    /// </summary>
    public string[] ObtenerAlcanzables(string origen)
    {
        bool[] visitado = RecorrerEnAnchura(ObtenerIndice(origen));
        var alcanzables = new ListaEnlazada<string>();
        for (int i = 0; i < _cantidadVertices; i++)
        {
            if (visitado[i])
            {
                alcanzables.AgregarAlFinal(_nombres[i]);
            }
        }
        return alcanzables.ToArray();
    }

    /// <summary>BFS desde <paramref name="inicio"/> con la <see cref="Cola{T}"/> propia; marca los vértices alcanzados.</summary>
    private bool[] RecorrerEnAnchura(int inicio)
    {
        var visitado = new bool[_cantidadVertices];
        var pendientes = new Cola<int>();
        visitado[inicio] = true;
        pendientes.Encolar(inicio);

        while (pendientes.IntentarDesencolar(out int actual))
        {
            for (int vecino = 0; vecino < _cantidadVertices; vecino++)
            {
                if (!visitado[vecino] && _matriz[actual, vecino] != SinArista)
                {
                    visitado[vecino] = true;
                    pendientes.Encolar(vecino);
                }
            }
        }
        return visitado;
    }

    public bool IntentarObtenerIndice(string nombre, out int indice)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            indice = -1;
            return false;
        }
        return _indicePorNombre.IntentarBuscar(nombre.Trim().ToUpperInvariant(), out indice);
    }

    // =====================================================================
    // Acceso interno para los algoritmos (Dijkstra)
    // =====================================================================

    /// <summary>Índice del vértice; lanza <see cref="ElementoNoEncontradoException"/> si no existe.</summary>
    internal int ObtenerIndice(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new ArgumentException("El nombre del vértice es obligatorio.", nameof(nombre));
        }
        if (IntentarObtenerIndice(nombre, out int indice))
        {
            return indice;
        }
        throw new ElementoNoEncontradoException($"El vértice '{nombre.Trim()}' no existe en la red de distribución.");
    }

    internal string NombreDe(int indice) => _nombres[indice];

    internal int PesoEntre(int origen, int destino) => _matriz[origen, destino];

    // =====================================================================
    // Utilidades
    // =====================================================================

    private static string Normalizar(string nombre, string nombreParametro)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new ArgumentException("El nombre del vértice no puede estar vacío.", nombreParametro);
        }
        return nombre.Trim().ToUpperInvariant();
    }

    private static int[,] CrearMatriz(int capacidad)
    {
        var matriz = new int[capacidad, capacidad];
        for (int i = 0; i < capacidad; i++)
        {
            for (int j = 0; j < capacidad; j++)
            {
                matriz[i, j] = SinArista;
            }
        }
        return matriz;
    }

    /// <summary>Duplica la capacidad de la matriz y los arreglos paralelos cuando se llenan (copia manual).</summary>
    private void AsegurarCapacidad(int requerida)
    {
        if (requerida <= _nombres.Length)
        {
            return;
        }

        int nuevaCapacidad = _nombres.Length * 2;
        while (nuevaCapacidad < requerida)
        {
            nuevaCapacidad *= 2;
        }

        int[,] nuevaMatriz = CrearMatriz(nuevaCapacidad);
        var nuevosNombres = new string[nuevaCapacidad];
        var nuevasSedes = new Sede?[nuevaCapacidad];
        for (int i = 0; i < _cantidadVertices; i++)
        {
            nuevosNombres[i] = _nombres[i];
            nuevasSedes[i] = _sedePorVertice[i];
            for (int j = 0; j < _cantidadVertices; j++)
            {
                nuevaMatriz[i, j] = _matriz[i, j];
            }
        }

        _matriz = nuevaMatriz;
        _nombres = nuevosNombres;
        _sedePorVertice = nuevasSedes;
    }
}

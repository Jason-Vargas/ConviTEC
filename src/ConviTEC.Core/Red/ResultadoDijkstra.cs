using ConviTEC.DataStructures.Lineales;

namespace ConviTEC.Core.Red;

/// <summary>
/// Distancias mínimas y predecesores desde un origen, calculados por <see cref="Dijkstra"/>.
/// Los arreglos están indexados igual que <see cref="GrafoDistribucion.ObtenerVertices"/>.
/// </summary>
public sealed class ResultadoDijkstra
{
    /// <summary>Valor de predecesor para el origen y los vértices inalcanzables.</summary>
    public const int SinPredecesor = -1;

    private readonly GrafoDistribucion _grafo;
    private readonly int[] _distancias;
    private readonly int[] _predecesores;

    internal ResultadoDijkstra(GrafoDistribucion grafo, int indiceOrigen, int[] distancias, int[] predecesores)
    {
        _grafo = grafo;
        IndiceOrigen = indiceOrigen;
        _distancias = distancias;
        _predecesores = predecesores;
    }

    public int IndiceOrigen { get; }

    public string Origen => _grafo.NombreDe(IndiceOrigen);

    /// <summary>Copia de las distancias (minutos). <see cref="GrafoDistribucion.SinArista"/> = inalcanzable.</summary>
    public int[] ObtenerDistancias() => Copiar(_distancias);

    /// <summary>Copia de los predecesores. <see cref="SinPredecesor"/> para el origen y los inalcanzables.</summary>
    public int[] ObtenerPredecesores() => Copiar(_predecesores);

    public bool EsAlcanzable(string destino) => _distancias[_grafo.ObtenerIndice(destino)] != GrafoDistribucion.SinArista;

    /// <summary>Tiempo mínimo hasta el destino, o null si es inalcanzable.</summary>
    public int? TiempoHasta(string destino)
    {
        int distancia = _distancias[_grafo.ObtenerIndice(destino)];
        return distancia == GrafoDistribucion.SinArista ? null : distancia;
    }

    /// <summary>
    /// Reconstruye el camino siguiendo los predecesores desde el destino hasta el origen (con la <see cref="Pila{T}"/>
    /// propia para invertir el orden). Destino inalcanzable → <see cref="CaminoMasCorto.Inalcanzable"/>.
    /// </summary>
    public CaminoMasCorto ObtenerCamino(string destino)
    {
        int indiceDestino = _grafo.ObtenerIndice(destino);
        string nombreDestino = _grafo.NombreDe(indiceDestino);
        if (_distancias[indiceDestino] == GrafoDistribucion.SinArista)
        {
            return CaminoMasCorto.Inalcanzable(Origen, nombreDestino);
        }

        var recorridoInverso = new Pila<string>();
        for (int actual = indiceDestino; actual != SinPredecesor; actual = _predecesores[actual])
        {
            recorridoInverso.Apilar(_grafo.NombreDe(actual));
        }

        var nodos = new string[recorridoInverso.Conteo];
        int posicion = 0;
        while (recorridoInverso.IntentarDesapilar(out string? nodo))
        {
            nodos[posicion++] = nodo;
        }
        return CaminoMasCorto.Alcanzable(Origen, nombreDestino, _distancias[indiceDestino], nodos);
    }

    internal int DistanciaA(int indice) => _distancias[indice];

    private static int[] Copiar(int[] origen)
    {
        var copia = new int[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = origen[i];
        }
        return copia;
    }
}

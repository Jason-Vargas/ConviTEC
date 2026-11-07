using System;
using ConviTEC.DataStructures.Monticulos;

namespace ConviTEC.Core.Red;

/// <summary>
/// Algoritmo de Dijkstra propio sobre la matriz de adyacencia de <see cref="GrafoDistribucion"/>,
/// con el <see cref="MonticuloMinimo{T}"/> propio como cola de prioridad.
/// <para>
/// Variante con "eliminación perezosa": cuando se mejora la distancia de un vértice se inserta de nuevo en el
/// montículo (en lugar de disminuir su clave); al extraer una entrada de un vértice ya visitado, se descarta.
/// </para>
/// <para>
/// Complejidad: O(V²) por recorrer la fila de la matriz de cada vértice extraído, más O(E log V) por el montículo.
/// Con matrices de adyacencia el término V² domina, lo cual es aceptable para una red de este tamaño.
/// </para>
/// Requiere pesos no negativos (garantizado: <c>Ruta</c> exige tiempo &gt; 0).
/// </summary>
public static class Dijkstra
{
    /// <summary>
    /// Calcula las distancias mínimas desde <paramref name="origen"/> a todos los vértices.
    /// Lanza <c>ElementoNoEncontradoException</c> si el origen no existe en la red.
    /// </summary>
    public static ResultadoDijkstra Calcular(GrafoDistribucion grafo, string origen)
    {
        ArgumentNullException.ThrowIfNull(grafo);
        int indiceOrigen = grafo.ObtenerIndice(origen);
        int cantidad = grafo.CantidadVertices;

        var distancias = new int[cantidad];
        var predecesores = new int[cantidad];
        var visitado = new bool[cantidad];
        for (int i = 0; i < cantidad; i++)
        {
            distancias[i] = GrafoDistribucion.SinArista;
            predecesores[i] = ResultadoDijkstra.SinPredecesor;
        }
        distancias[indiceOrigen] = 0;

        var monticulo = new MonticuloMinimo<int>(cantidad);
        monticulo.Insertar(indiceOrigen, 0);

        while (monticulo.IntentarExtraerMinimo(out int actual, out _))
        {
            if (visitado[actual])
            {
                continue; // Entrada obsoleta: ya se fijó una distancia menor para este vértice.
            }
            visitado[actual] = true;

            // Relajación de todas las aristas que salen de "actual" (recorriendo su fila de la matriz).
            for (int vecino = 0; vecino < cantidad; vecino++)
            {
                if (visitado[vecino])
                {
                    continue;
                }
                int peso = grafo.PesoEntre(actual, vecino);
                if (peso == GrafoDistribucion.SinArista)
                {
                    continue;
                }

                long candidata = (long)distancias[actual] + peso; // long: evita desbordamiento.
                if (candidata < distancias[vecino])
                {
                    distancias[vecino] = (int)candidata;
                    predecesores[vecino] = actual;
                    monticulo.Insertar(vecino, candidata);
                }
            }
        }

        return new ResultadoDijkstra(grafo, indiceOrigen, distancias, predecesores);
    }

    /// <summary>Atajo: camino más corto entre dos vértices (resultado explícito si es inalcanzable).</summary>
    public static CaminoMasCorto BuscarCamino(GrafoDistribucion grafo, string origen, string destino)
    {
        return Calcular(grafo, origen).ObtenerCamino(destino);
    }
}

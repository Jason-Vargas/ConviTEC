using System;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Red;

namespace ConviTEC.Tests.Core;

public class DijkstraTests
{
    private readonly GrafoDistribucion _red = RedDePrueba.CrearRedOficial();

    [Fact]
    public void SanJoseALimon_Son180MinutosViaCartagoParaisoTurrialba()
    {
        // Alternativas: vía Guápiles–Siquirres = 70+55+65 = 190; vía Guápiles–Turrialba = 70+80+75 = 225.
        // La correcta es vía Cartago–Paraíso–Turrialba = 45+15+45+75 = 180.
        CaminoMasCorto camino = Dijkstra.BuscarCamino(_red, "San José", "Limón");

        Assert.True(camino.EsAlcanzable);
        Assert.Equal(180, camino.TiempoMinutos);
        Assert.Equal(new[] { "San José", "Cartago", "Paraíso", "Turrialba", "Limón" }, camino.Nodos);
        Assert.Equal(4, camino.CantidadTramos);
    }

    [Fact]
    public void CartagoALimon_Son135Minutos()
    {
        CaminoMasCorto camino = Dijkstra.BuscarCamino(_red, "Cartago", "Limón");

        Assert.Equal(135, camino.TiempoMinutos);
        Assert.Equal(new[] { "Cartago", "Paraíso", "Turrialba", "Limón" }, camino.Nodos);
    }

    [Theory]
    [InlineData("Puntarenas", "San José", 115, new[] { "Puntarenas", "Alajuela", "San José" })]
    [InlineData("Heredia", "Cartago", 65, new[] { "Heredia", "San José", "Cartago" })]
    [InlineData("Orotina", "Heredia", 75, new[] { "Orotina", "Alajuela", "Heredia" })]
    [InlineData("Limón", "San José", 180, new[] { "Limón", "Turrialba", "Paraíso", "Cartago", "San José" })]
    [InlineData("Guápiles", "Limón", 120, new[] { "Guápiles", "Siquirres", "Limón" })]
    [InlineData("Liberia", "Cañas", 65, new[] { "Liberia", "Cañas" })]
    [InlineData("Puntarenas", "Limón", 295, new[] { "Puntarenas", "Alajuela", "San José", "Cartago", "Paraíso", "Turrialba", "Limón" })]
    public void CaminosConocidos(string origen, string destino, int tiempo, string[] nodos)
    {
        CaminoMasCorto camino = Dijkstra.BuscarCamino(_red, origen, destino);

        Assert.Equal(tiempo, camino.TiempoMinutos);
        Assert.Equal(nodos, camino.Nodos);
    }

    [Fact]
    public void LiberiaASanJose_EsInalcanzableConResultadoExplicito()
    {
        CaminoMasCorto camino = Dijkstra.BuscarCamino(_red, "Liberia", "San José");

        Assert.False(camino.EsAlcanzable);
        Assert.Null(camino.TiempoMinutos);
        Assert.Empty(camino.Nodos);
        Assert.Equal(0, camino.CantidadTramos);
        Assert.Equal("Liberia", camino.Origen);
        Assert.Equal("San José", camino.Destino);
        Assert.Contains("inalcanzable", camino.ToString());
    }

    [Fact]
    public void OrigenIgualADestino_TiempoCeroYCaminoDeUnNodo()
    {
        CaminoMasCorto camino = Dijkstra.BuscarCamino(_red, "Heredia", "heredia");

        Assert.Equal(0, camino.TiempoMinutos);
        Assert.Equal(new[] { "Heredia" }, camino.Nodos);
        Assert.Equal(0, camino.CantidadTramos);
    }

    [Fact]
    public void DistanciasYPredecesores_DesdeSanJose()
    {
        ResultadoDijkstra resultado = Dijkstra.Calcular(_red, "San José");
        string[] vertices = _red.ObtenerVertices();
        int[] distancias = resultado.ObtenerDistancias();
        int[] predecesores = resultado.ObtenerPredecesores();
        int sanJose = IndiceDe(vertices, "San José");

        Assert.Equal("San José", resultado.Origen);
        Assert.Equal(0, distancias[sanJose]);
        Assert.Equal(ResultadoDijkstra.SinPredecesor, predecesores[sanJose]);
        Assert.Equal(20, resultado.TiempoHasta("Heredia"));
        Assert.Equal(105, resultado.TiempoHasta("Turrialba"));
        Assert.Equal(125, resultado.TiempoHasta("Siquirres"));
        Assert.Null(resultado.TiempoHasta("Liberia"));
        Assert.False(resultado.EsAlcanzable("Cañas"));

        for (int i = 0; i < vertices.Length; i++)
        {
            bool esIsla = vertices[i] == "Liberia" || vertices[i] == "Cañas";
            Assert.Equal(esIsla, distancias[i] == GrafoDistribucion.SinArista);
            if (esIsla)
            {
                Assert.Equal(ResultadoDijkstra.SinPredecesor, predecesores[i]);
            }
        }
    }

    [Fact]
    public void VerticesInexistentes_Lanzan()
    {
        Assert.Throws<ElementoNoEncontradoException>(() => Dijkstra.Calcular(_red, "Narnia"));
        Assert.Throws<ElementoNoEncontradoException>(() => Dijkstra.Calcular(_red, "San José").ObtenerCamino("Narnia"));
        Assert.Throws<ArgumentNullException>(() => Dijkstra.Calcular(null!, "San José"));
    }

    [Fact]
    public void CaminoDeUnaSolaArista_PrefiereElDesvioMasCorto()
    {
        // A-C directo cuesta 100, pero A-B-C cuesta 3.
        var grafo = new GrafoDistribucion();
        grafo.AgregarRuta(new Ruta("1", "A", "C", 100));
        grafo.AgregarRuta(new Ruta("2", "A", "B", 1));
        grafo.AgregarRuta(new Ruta("3", "B", "C", 2));

        CaminoMasCorto camino = Dijkstra.BuscarCamino(grafo, "A", "C");

        Assert.Equal(3, camino.TiempoMinutos);
        Assert.Equal(new[] { "A", "B", "C" }, camino.Nodos);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    public void TodosLosPares_CoincidenConFloydWarshall(int semilla)
    {
        GrafoDistribucion grafo = semilla == 1 ? _red : CrearGrafoAleatorio(semilla, 25, 40);
        string[] vertices = grafo.ObtenerVertices();
        int[,] referencia = FloydWarshall(grafo.ObtenerMatrizAdyacencia());

        for (int i = 0; i < vertices.Length; i++)
        {
            ResultadoDijkstra resultado = Dijkstra.Calcular(grafo, vertices[i]);
            int[] distancias = resultado.ObtenerDistancias();
            for (int j = 0; j < vertices.Length; j++)
            {
                Assert.Equal(referencia[i, j], distancias[j]);

                // El camino reconstruido debe sumar exactamente la distancia.
                CaminoMasCorto camino = resultado.ObtenerCamino(vertices[j]);
                if (camino.EsAlcanzable)
                {
                    string[] nodos = camino.Nodos;
                    int suma = 0;
                    for (int k = 1; k < nodos.Length; k++)
                    {
                        suma += grafo.TiempoDirecto(nodos[k - 1], nodos[k])!.Value;
                    }
                    Assert.Equal(distancias[j], suma);
                }
            }
        }
    }

    /// <summary>Búsqueda lineal propia (Array.IndexOf está prohibido por las reglas del proyecto).</summary>
    private static int IndiceDe(string[] arreglo, string valor)
    {
        for (int i = 0; i < arreglo.Length; i++)
        {
            if (arreglo[i] == valor)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Floyd–Warshall O(V³) como referencia independiente para validar Dijkstra.</summary>
    private static int[,] FloydWarshall(int[,] adyacencia)
    {
        int n = adyacencia.GetLength(0);
        var d = new int[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                d[i, j] = adyacencia[i, j];
            }
        }
        for (int k = 0; k < n; k++)
        {
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    if (d[i, k] == GrafoDistribucion.SinArista || d[k, j] == GrafoDistribucion.SinArista)
                    {
                        continue;
                    }
                    if (d[i, k] + d[k, j] < d[i, j])
                    {
                        d[i, j] = d[i, k] + d[k, j];
                    }
                }
            }
        }
        return d;
    }

    private static GrafoDistribucion CrearGrafoAleatorio(int semilla, int vertices, int aristas)
    {
        var aleatorio = new Random(semilla);
        var grafo = new GrafoDistribucion();
        for (int i = 0; i < vertices; i++)
        {
            grafo.AgregarVertice($"V{i}");
        }
        int creadas = 0;
        while (creadas < aristas)
        {
            int a = aleatorio.Next(vertices);
            int b = aleatorio.Next(vertices);
            if (a == b || grafo.TiempoDirecto($"V{a}", $"V{b}") is not null)
            {
                continue;
            }
            grafo.AgregarRuta(new Ruta($"R{creadas}", $"V{a}", $"V{b}", aleatorio.Next(1, 100)));
            creadas++;
        }
        return grafo;
    }
}

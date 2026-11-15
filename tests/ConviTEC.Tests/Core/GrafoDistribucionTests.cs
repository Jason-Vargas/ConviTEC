using System;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Red;
using ConviTEC.Domain.Sedes;

namespace ConviTEC.Tests.Core;

public class GrafoDistribucionTests
{
    private readonly GrafoDistribucion _red = RedDePrueba.CrearRedOficial();

    // ---------------- Estructura ----------------

    [Fact]
    public void RedOficial_TieneTreceVerticesQuinceRutasYCuatroSedes()
    {
        Assert.Equal(13, _red.CantidadVertices);
        Assert.Equal(15, _red.CantidadRutas);
        Assert.Equal(4, _red.CantidadSedes);
        Assert.Equal("R01", _red.ObtenerRutas()[0].Id);
    }

    [Fact]
    public void GrafoVacio_NoTieneVerticesNiRutas()
    {
        var grafo = new GrafoDistribucion();

        Assert.Equal(0, grafo.CantidadVertices);
        Assert.Empty(grafo.ObtenerVertices());
        Assert.Empty(grafo.ObtenerRutas());
        Assert.Empty(grafo.ObtenerSedes());
        Assert.Empty(grafo.ObtenerMatrizAdyacencia());
        Assert.False(grafo.ContieneVertice("San José"));
    }

    [Fact]
    public void MatrizDeAdyacencia_EsSimetricaConDiagonalCeroYSinAristaDondeNoHayRuta()
    {
        int[,] matriz = _red.ObtenerMatrizAdyacencia();
        string[] vertices = _red.ObtenerVertices();
        int n = vertices.Length;

        Assert.Equal(n, matriz.GetLength(0));
        for (int i = 0; i < n; i++)
        {
            Assert.Equal(0, matriz[i, i]);
            for (int j = 0; j < n; j++)
            {
                Assert.Equal(matriz[i, j], matriz[j, i]);
            }
        }

        // 15 rutas no dirigidas = 30 celdas con peso fuera de la diagonal.
        int celdasConRuta = 0;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                if (i != j && matriz[i, j] != GrafoDistribucion.SinArista)
                {
                    celdasConRuta++;
                }
            }
        }
        Assert.Equal(30, celdasConRuta);
    }

    [Fact]
    public void TiempoDirecto_ExisteEnAmbosSentidosONull()
    {
        Assert.Equal(20, _red.TiempoDirecto("San José", "Heredia"));
        Assert.Equal(20, _red.TiempoDirecto("Heredia", "San José"));
        Assert.Equal(80, _red.TiempoDirecto("Turrialba", "Guápiles"));
        Assert.Null(_red.TiempoDirecto("Liberia", "San José"));
    }

    [Fact]
    public void NombresDeVertice_IgnoranMayusculasYEspacios()
    {
        Assert.True(_red.ContieneVertice("  san josé "));
        Assert.Equal("San José", _red.ObtenerNombreCanonico("SAN JOSÉ"));
        Assert.False(_red.ContieneVertice("San Jose")); // Sin tilde es otro nombre.
        Assert.False(_red.ContieneVertice(""));
    }

    [Fact]
    public void ObtenerVecinos_DevuelveLasConexionesDirectas()
    {
        Assert.Equal(new[] { "Alajuela", "Heredia", "Cartago", "Guápiles" }, _red.ObtenerVecinos("San José"));
        Assert.Equal(new[] { "Cañas" }, _red.ObtenerVecinos("Liberia"));
    }

    [Fact]
    public void VerticeInexistente_LanzaElementoNoEncontrado()
    {
        Assert.Throws<ElementoNoEncontradoException>(() => _red.ObtenerNombreCanonico("Narnia"));
        Assert.Throws<ElementoNoEncontradoException>(() => _red.TiempoDirecto("Narnia", "Limón"));
        Assert.Throws<ElementoNoEncontradoException>(() => _red.ObtenerVecinos("Narnia"));
        Assert.Throws<ArgumentException>(() => _red.ObtenerVecinos(" "));
    }

    // ---------------- Validación de rutas ----------------

    [Theory]
    [InlineData(-10)]
    [InlineData(0)]
    public void Ruta_TiempoNoPositivo_SeRechaza(int tiempo)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Ruta("R99", "A", "B", tiempo));
    }

    [Theory]
    [InlineData("", "A", "B")]
    [InlineData("R1", "", "B")]
    [InlineData("R1", "A", "  ")]
    public void Ruta_DatosVacios_SeRechazan(string id, string origen, string destino)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Ruta(id, origen, destino, 10));
    }

    [Fact]
    public void Ruta_OrigenIgualADestino_SeRechaza()
    {
        Assert.Throws<ArgumentException>(() => new Ruta("R1", "Cartago", " cartago ", 10));
    }

    [Theory]
    [InlineData("San José", "Heredia")]
    [InlineData("heredia", "SAN JOSÉ")] // Sentido inverso: en un grafo no dirigido también es duplicada.
    public void RutaDuplicada_SeRechazaSinModificarLaRed(string origen, string destino)
    {
        Assert.Throws<ArgumentException>(() => _red.AgregarRuta(new Ruta("R99", origen, destino, 5)));
        Assert.Equal(15, _red.CantidadRutas);
        Assert.Equal(20, _red.TiempoDirecto("San José", "Heredia"));
    }

    [Fact]
    public void RutaConIdRepetido_SeRechaza()
    {
        Assert.Throws<ClaveDuplicadaException>(() => _red.AgregarRuta(new Ruta("r01", "Cartago", "Heredia", 30)));
        Assert.Null(_red.TiempoDirecto("Cartago", "Heredia"));
    }

    [Fact]
    public void RutaNula_Lanza()
    {
        Assert.Throws<ArgumentNullException>(() => _red.AgregarRuta(null!));
    }

    [Fact]
    public void MuchosVertices_LaMatrizCreceYConservaLasRutas()
    {
        var grafo = new GrafoDistribucion();
        for (int i = 0; i < 60; i++)
        {
            grafo.AgregarRuta(new Ruta($"R{i}", $"V{i}", $"V{i + 1}", i + 1));
        }

        Assert.Equal(61, grafo.CantidadVertices);
        Assert.Equal(1, grafo.TiempoDirecto("V0", "V1"));
        Assert.Equal(60, grafo.TiempoDirecto("V60", "V59"));
        Assert.Null(grafo.TiempoDirecto("V0", "V60"));
        Assert.Equal(1830, Dijkstra.BuscarCamino(grafo, "V0", "V60").TiempoMinutos); // 1 + 2 + ... + 60
    }

    // ---------------- Alcanzabilidad ----------------

    [Theory]
    [InlineData("Liberia", "Cañas", true)]
    [InlineData("Cañas", "Liberia", true)]
    [InlineData("Liberia", "San José", false)]
    [InlineData("Liberia", "Limón", false)]
    [InlineData("Limón", "Puntarenas", true)]
    [InlineData("Cañas", "Heredia", false)]
    [InlineData("Heredia", "Heredia", true)]
    public void EsAlcanzable_SegunComponentesDeLaRed(string origen, string destino, bool esperado)
    {
        Assert.Equal(esperado, _red.EsAlcanzable(origen, destino));
    }

    [Fact]
    public void EsAlcanzable_VerticeInexistente_Lanza()
    {
        Assert.Throws<ElementoNoEncontradoException>(() => _red.EsAlcanzable("San José", "Narnia"));
    }

    // ---------------- Sedes ----------------

    [Fact]
    public void Sedes_MarcadasEnSusVertices()
    {
        Assert.True(_red.EsSede("san josé"));
        Assert.False(_red.EsSede("Heredia"));
        Assert.True(_red.IntentarObtenerSedeEnVertice("Limón", out Sede? limon));
        Assert.Equal("LIM", limon.Codigo);
        Assert.Equal("Alajuela", _red.ObtenerSede("ala").UbicacionNodo);
        Assert.Equal(new[] { "ALA", "LIB", "LIM", "SJO" }, CodigosDe(_red.ObtenerSedes()));
    }

    [Fact]
    public void Sede_Inexistente_LanzaOFalse()
    {
        Assert.Throws<ElementoNoEncontradoException>(() => _red.ObtenerSede("XYZ"));
        Assert.False(_red.IntentarObtenerSede("XYZ", out _));
    }

    [Fact]
    public void Sede_CodigoRepetidoOVerticeOcupado_SeRechaza()
    {
        Assert.Throws<ClaveDuplicadaException>(() => _red.RegistrarSede(new Sede("SJO", "Otra", "Heredia")));
        Assert.Throws<ArgumentException>(() => _red.RegistrarSede(new Sede("SJ2", "San José 2", "San José")));
        Assert.Equal(4, _red.CantidadSedes);
    }

    [Fact]
    public void Sede_EnVerticeNuevo_QuedaAisladaEInalcanzable()
    {
        _red.RegistrarSede(new Sede("NIC", "Nicoya", "Nicoya"));

        Assert.True(_red.ContieneVertice("Nicoya"));
        Assert.Empty(_red.ObtenerVecinos("Nicoya"));
        Assert.False(_red.EsAlcanzable("Nicoya", "San José"));
    }

    private static string[] CodigosDe(Sede[] sedes)
    {
        var codigos = new string[sedes.Length];
        for (int i = 0; i < sedes.Length; i++)
        {
            codigos[i] = sedes[i].Codigo;
        }
        return codigos;
    }
}

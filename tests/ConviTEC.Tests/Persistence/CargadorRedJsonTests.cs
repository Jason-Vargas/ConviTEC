using System;
using System.IO;
using System.Text;
using ConviTEC.Core.Red;
using ConviTEC.Domain.Sedes;
using ConviTEC.Persistence.Red;

namespace ConviTEC.Tests.Persistence;

public sealed class CargadorRedJsonTests : IDisposable
{
    private readonly string _directorio = Path.Combine(Path.GetTempPath(), "convitec-pruebas", Guid.NewGuid().ToString("N"));

    public CargadorRedJsonTests()
    {
        Directory.CreateDirectory(_directorio);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directorio, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void GrafoRealDelRepositorio_CargaLasQuinceRutasYCuatroSedesSinAdvertencias()
    {
        string ruta = Path.Combine(BuscarRaizRepositorio(), "data", "grafo.json");

        ResultadoCargaRed resultado = CargadorRedJson.Cargar(ruta);
        GrafoDistribucion grafo = resultado.Grafo;

        Assert.Empty(resultado.ObtenerAdvertencias());
        Assert.Equal(13, grafo.CantidadVertices);
        Assert.Equal(15, grafo.CantidadRutas);
        Assert.Equal(4, grafo.CantidadSedes);
        Assert.Equal(65, grafo.TiempoDirecto("Siquirres", "Limón"));
        Assert.Equal("Limón", grafo.ObtenerSede("LIM").UbicacionNodo);
        Assert.Equal(180, Dijkstra.BuscarCamino(grafo, "San José", "Limón").TiempoMinutos);
        Assert.False(grafo.EsAlcanzable("Liberia", "San José"));
    }

    /// <summary>Las 15 rutas EXACTAS del enunciado (no dirigidas, tiempo en minutos): Id, extremos y minutos.</summary>
    private static readonly (string Id, string A, string B, int Minutos)[] RutasDelEnunciado =
    {
        ("R01", "Liberia", "Cañas", 65),
        ("R02", "Puntarenas", "Orotina", 45),
        ("R03", "Puntarenas", "Alajuela", 80),
        ("R04", "Orotina", "Alajuela", 55),
        ("R05", "Alajuela", "San José", 35),
        ("R06", "Alajuela", "Heredia", 20),
        ("R07", "San José", "Heredia", 20),
        ("R08", "San José", "Cartago", 45),
        ("R09", "Cartago", "Paraíso", 15),
        ("R10", "Paraíso", "Turrialba", 45),
        ("R11", "San José", "Guápiles", 70),
        ("R12", "Guápiles", "Siquirres", 55),
        ("R13", "Siquirres", "Limón", 65),
        ("R14", "Turrialba", "Limón", 75),
        ("R15", "Guápiles", "Turrialba", 80),
    };

    [Fact]
    public void GrafoReal_TieneExactamenteLasQuinceRutasDelEnunciado()
    {
        GrafoDistribucion grafo = CargadorRedJson.Cargar(Path.Combine(BuscarRaizRepositorio(), "data", "grafo.json")).Grafo;

        Assert.Equal(RutasDelEnunciado.Length, grafo.CantidadRutas);   // Ni una más ni una menos.
        ConviTEC.Domain.Red.Ruta[] rutas = grafo.ObtenerRutas();
        foreach ((string id, string a, string b, int minutos) in RutasDelEnunciado)
        {
            ConviTEC.Domain.Red.Ruta ruta = Assert.Single(rutas, r => r.Id == id);
            Assert.Equal(a, ruta.Origen);
            Assert.Equal(b, ruta.Destino);
            Assert.Equal(minutos, ruta.TiempoMinutos);
            Assert.Equal(minutos, grafo.TiempoDirecto(a, b));   // No dirigido: el mismo tiempo en ambos sentidos.
            Assert.Equal(minutos, grafo.TiempoDirecto(b, a));
        }
        Assert.Equal(4, grafo.CantidadSedes);
        Assert.Equal("Liberia", grafo.ObtenerSede("LIB").UbicacionNodo);
        Assert.Equal("Alajuela", grafo.ObtenerSede("ALA").UbicacionNodo);
        Assert.Equal("San José", grafo.ObtenerSede("SJO").UbicacionNodo);
        Assert.Equal("Limón", grafo.ObtenerSede("LIM").UbicacionNodo);
    }

    [Fact]
    public void GrafoReal_CadaSedeTieneUbicacionYCoordenadasAproximadasEnCostaRica()
    {
        GrafoDistribucion grafo = CargadorRedJson.Cargar(Path.Combine(BuscarRaizRepositorio(), "data", "grafo.json")).Grafo;

        foreach (string codigo in new[] { "LIB", "ALA", "SJO", "LIM" })
        {
            Sede sede = grafo.ObtenerSede(codigo);
            Assert.False(string.IsNullOrWhiteSpace(sede.Ubicacion), $"{codigo} sin ubicación descriptiva");
            Assert.InRange(sede.Latitud!.Value, 8.0, 11.5);      // Costa Rica.
            Assert.InRange(sede.Longitud!.Value, -86.0, -82.5);
        }
        Assert.Equal("Liberia, Guanacaste", grafo.ObtenerSede("LIB").Ubicacion);
    }

    [Fact]
    public void CoordenadasInvalidas_SeIgnoranConAdvertenciaPeroLaSedeSeConserva()
    {
        string ruta = Escribir("""
            { "sedes": [
                { "codigo": "AAA", "nombre": "Buena", "ubicacionNodo": "A", "ubicacion": "Ciudad A", "latitud": 10.5, "longitud": -84.2 },
                { "codigo": "BBB", "nombre": "Fuera de rango", "ubicacionNodo": "B", "ubicacion": "Ciudad B", "latitud": 123.0, "longitud": -84.2 },
                { "codigo": "CCC", "nombre": "Una sola", "ubicacionNodo": "C", "latitud": 9.9 },
                { "codigo": "DDD", "nombre": "Sin datos", "ubicacionNodo": "D" } ],
              "rutas": [ { "id": "R1", "origen": "A", "destino": "B", "tiempo": 10 }, { "id": "R2", "origen": "B", "destino": "C", "tiempo": 5 } ] }
            """);

        ResultadoCargaRed resultado = CargadorRedJson.Cargar(ruta);

        Assert.Equal(4, resultado.Grafo.CantidadSedes);                       // Ninguna sede se descarta por sus coordenadas.
        Assert.Equal(10.5, resultado.Grafo.ObtenerSede("AAA").Latitud);
        Assert.Null(resultado.Grafo.ObtenerSede("BBB").Latitud);              // Coordenadas ignoradas...
        Assert.Equal("Ciudad B", resultado.Grafo.ObtenerSede("BBB").Ubicacion); // ...pero conserva la ubicación.
        Assert.Null(resultado.Grafo.ObtenerSede("CCC").Latitud);
        Assert.Null(resultado.Grafo.ObtenerSede("DDD").Ubicacion);            // Sin datos opcionales: válido.
        Assert.Contains(resultado.ObtenerAdvertencias(), a => a.Contains("BBB") && a.Contains("latitud"));
        Assert.Contains(resultado.ObtenerAdvertencias(), a => a.Contains("CCC") && a.Contains("juntas"));
    }

    [Fact]
    public void RutasYSedesInvalidas_SeOmitenConAdvertenciaYElRestoCarga()
    {
        string ruta = Escribir("""
            {
              "sedes": [
                { "codigo": "AAA", "nombre": "Sede A", "ubicacionNodo": "A" },
                { "codigo": "", "nombre": "Sin código", "ubicacionNodo": "B" },
                { "codigo": "AAA", "nombre": "Repetida", "ubicacionNodo": "B" },
                { "codigo": "ZZZ", "nombre": "Aislada", "ubicacionNodo": "Isla" },
                null
              ],
              "rutas": [
                { "id": "R1", "origen": "A", "destino": "B", "tiempo": 10 },
                { "id": "R2", "origen": "B", "destino": "C", "tiempo": -5 },
                { "id": "R3", "origen": "B", "destino": "C", "tiempo": 0 },
                { "id": "R4", "origen": "", "destino": "C", "tiempo": 5 },
                { "id": "R5", "origen": "B", "destino": "A", "tiempo": 7 },
                { "id": "R1", "origen": "C", "destino": "D", "tiempo": 7 },
                { "id": "R6", "origen": "C", "destino": "c", "tiempo": 7 },
                { "id": "R7", "origen": "B", "destino": "C", "tiempo": 12 },
                null
              ]
            }
            """);

        ResultadoCargaRed resultado = CargadorRedJson.Cargar(ruta);
        GrafoDistribucion grafo = resultado.Grafo;

        Assert.Equal(2, grafo.CantidadRutas); // R1 y R7.
        Assert.Equal(10, grafo.TiempoDirecto("A", "B"));
        Assert.Equal(12, grafo.TiempoDirecto("B", "C"));
        Assert.Equal(2, grafo.CantidadSedes); // AAA y ZZZ (aislada).
        Assert.False(grafo.EsAlcanzable("Isla", "A"));

        // 7 rutas omitidas + 3 sedes omitidas + 1 aviso de sede aislada.
        string[] advertencias = resultado.ObtenerAdvertencias();
        Assert.Equal(11, advertencias.Length);
        Assert.Contains(advertencias, a => a.Contains("R2"));
        Assert.Contains(advertencias, a => a.Contains("aislada"));
    }

    [Fact]
    public void ArchivoSinRutasNiSedes_CargaVacioConAdvertencias()
    {
        ResultadoCargaRed resultado = CargadorRedJson.Cargar(Escribir("{ }"));

        Assert.Equal(0, resultado.Grafo.CantidadVertices);
        Assert.Equal(2, resultado.ObtenerAdvertencias().Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("{ \"rutas\": [ { \"id\": \"R1\", ")]
    [InlineData("{ \"rutas\": [ { \"id\": \"R1\", \"origen\": \"A\", \"destino\": \"B\", \"tiempo\": \"rápido\" } ] }")]
    public void ArchivoVacioOCorrupto_LanzaConfiguracionInvalida(string contenido)
    {
        Assert.Throws<ConfiguracionRedInvalidaException>(() => CargadorRedJson.Cargar(Escribir(contenido)));
    }

    [Fact]
    public void ArchivoInexistente_LanzaConfiguracionInvalida()
    {
        Assert.Throws<ConfiguracionRedInvalidaException>(() => CargadorRedJson.Cargar(Path.Combine(_directorio, "no-existe.json")));
        Assert.Throws<ArgumentException>(() => CargadorRedJson.Cargar(" "));
    }

    private string Escribir(string contenido)
    {
        string ruta = Path.Combine(_directorio, $"grafo-{Guid.NewGuid():N}.json");
        File.WriteAllText(ruta, contenido, Encoding.UTF8);
        return ruta;
    }

    private static string BuscarRaizRepositorio()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "ConviTEC.sln")))
        {
            directorio = directorio.Parent;
        }
        return directorio?.FullName ?? throw new InvalidOperationException("No se encontró ConviTEC.sln.");
    }
}

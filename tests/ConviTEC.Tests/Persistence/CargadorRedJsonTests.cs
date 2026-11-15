using System;
using System.IO;
using System.Text;
using ConviTEC.Core.Red;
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

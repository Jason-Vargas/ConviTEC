using System;
using System.IO;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Persistence;

namespace ConviTEC.Tests.Persistence;

/// <summary>
/// Valida que los archivos versionados en data/seed sean correctos. Usa la semilla real
/// pero escribe los datos de la sede en una carpeta temporal (no ensucia el repositorio).
/// </summary>
public sealed class SemillaRealTests : IDisposable
{
    private readonly string _raizTemporal = Path.Combine(Path.GetTempPath(), "convitec-pruebas", Guid.NewGuid().ToString("N"));
    private readonly string _semillaReal = Path.Combine(BuscarRaizRepositorio(), "data", "seed");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_raizTemporal, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Theory]
    [InlineData("LIB", "P013")]
    [InlineData("ALA", "P016")]
    [InlineData("SJO", "P015")]
    [InlineData("LIM", "P014")]
    public void CadaSede_CargaSuSemillaSinAdvertenciasYConSuProductoExclusivo(string sede, string productoExclusivo)
    {
        var repositorio = new RepositorioSedeJson(sede, _raizTemporal, _semillaReal);

        Assert.Empty(repositorio.ObtenerAdvertenciasCarga());
        Assert.True(repositorio.ObtenerInventario().Length >= 10);
        Assert.True(repositorio.IntentarObtenerItem(productoExclusivo, out ItemInventario? exclusivo));
        Assert.True(exclusivo.Cantidad > 0);
    }

    [Theory]
    [InlineData("P013", "LIB")]
    [InlineData("P014", "LIM")]
    [InlineData("P015", "SJO")]
    [InlineData("P016", "ALA")]
    public void ProductosExclusivos_SoloEstanEnUnaSede(string producto, string unicaSede)
    {
        foreach (string sede in new[] { "LIB", "ALA", "SJO", "LIM" })
        {
            var repositorio = new RepositorioSedeJson(sede, _raizTemporal, _semillaReal);
            Assert.Equal(sede == unicaSede, repositorio.IntentarObtenerItem(producto, out _));
        }
    }

    private static string BuscarRaizRepositorio()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "ConviTEC.sln")))
        {
            directorio = directorio.Parent;
        }
        return directorio?.FullName
            ?? throw new InvalidOperationException("No se encontró la raíz del repositorio (ConviTEC.sln).");
    }
}

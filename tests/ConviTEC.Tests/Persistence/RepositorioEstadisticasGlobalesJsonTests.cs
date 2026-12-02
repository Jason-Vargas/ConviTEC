using System;
using System.IO;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Persistence;

namespace ConviTEC.Tests.Persistence;

/// <summary>Persistencia de las copias remotas de estadísticas (estadisticas_global.json): guardado, reinicio y archivos dañados.</summary>
public sealed class RepositorioEstadisticasGlobalesJsonTests : IDisposable
{
    private static readonly DateTime Fecha = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly EntornoPruebasPersistencia _entorno = new();

    public void Dispose() => _entorno.Dispose();

    private RepositorioEstadisticasGlobalesJson Crear(string sede = "SJO") => new(sede, _entorno.Raiz);

    private string Ruta(string sede = "SJO") => _entorno.RutaArchivo(sede, RepositorioEstadisticasGlobalesJson.NombreArchivo);

    private static EstadisticasSede Estadisticas(string sede, string producto = "P001", string idPedido = "ALA-0001") => new(sede, Fecha,
        new[] { new IngresoProducto(producto, "Arroz", 3, 4050.50m) },
        new[] { new PedidoEntregadoSede(idPedido, "Cartago", Fecha.AddHours(-3), Fecha.AddHours(-2), 4050.50m, 65) });

    [Fact]
    public void SinArchivo_SeCreaVacioSinAdvertencias()
    {
        RepositorioEstadisticasGlobalesJson repositorio = Crear();

        Assert.Empty(repositorio.ObtenerEstadisticasRemotas());
        Assert.Empty(repositorio.ObtenerAdvertenciasCarga());
        Assert.True(File.Exists(Ruta()));
    }

    [Fact]
    public void Actualizar_PersisteYSobreviveAlReinicio()
    {
        RepositorioEstadisticasGlobalesJson repositorio = Crear();
        repositorio.ActualizarEstadisticasRemotas(Estadisticas("LIM"));
        repositorio.ActualizarEstadisticasRemotas(Estadisticas("ALA"));

        RepositorioEstadisticasGlobalesJson reiniciado = Crear();

        EstadisticasSede[] remotas = reiniciado.ObtenerEstadisticasRemotas();
        Assert.Equal(new[] { "ALA", "LIM" }, new[] { remotas[0].CodigoSede, remotas[1].CodigoSede });   // AVL por código de sede.
        Assert.True(reiniciado.IntentarObtenerEstadisticasRemotas("lim", out EstadisticasSede? lim));
        Assert.Equal(Fecha, lim.FechaActualizacion);
        IngresoProducto ingreso = Assert.Single(lim.ObtenerIngresos());
        Assert.Equal(("P001", 3, 4050.50m), (ingreso.CodigoProducto, ingreso.UnidadesVendidas, ingreso.Ingresos));
        PedidoEntregadoSede pedido = Assert.Single(lim.ObtenerPedidosEntregados());
        Assert.Equal(("ALA-0001", 65d, 4050.50m), (pedido.IdPedido, pedido.TiempoTrasladoMinutos, pedido.Monto));
        Assert.Empty(reiniciado.ObtenerAdvertenciasCarga());
    }

    [Fact]
    public void Actualizar_ReemplazaLaCopiaAnteriorDeLaMismaSede()
    {
        RepositorioEstadisticasGlobalesJson repositorio = Crear();
        repositorio.ActualizarEstadisticasRemotas(Estadisticas("ALA", "P001"));
        repositorio.ActualizarEstadisticasRemotas(Estadisticas("ALA", "P002"));

        EstadisticasSede unica = Assert.Single(Crear().ObtenerEstadisticasRemotas());
        Assert.Equal("P002", Assert.Single(unica.ObtenerIngresos()).CodigoProducto);
    }

    [Fact]
    public void Actualizar_ConLaPropiaSede_Lanza()
    {
        RepositorioEstadisticasGlobalesJson repositorio = Crear("SJO");

        Assert.Throws<ArgumentException>(() => repositorio.ActualizarEstadisticasRemotas(Estadisticas("SJO")));
        Assert.Throws<ArgumentNullException>(() => repositorio.ActualizarEstadisticasRemotas(null!));
        Assert.Empty(repositorio.ObtenerEstadisticasRemotas());
    }

    [Fact]
    public void SedeInexistenteOCodigoVacio()
    {
        RepositorioEstadisticasGlobalesJson repositorio = Crear();

        Assert.False(repositorio.IntentarObtenerEstadisticasRemotas("XXX", out _));
        Assert.Throws<ArgumentException>(() => repositorio.IntentarObtenerEstadisticasRemotas(" ", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    [InlineData("{ esto no es json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("null")]
    public void ArchivoVacioOCorrupto_SeRespaldaYSeReinicializa(string contenido)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Ruta())!);
        File.WriteAllText(Ruta(), contenido);

        RepositorioEstadisticasGlobalesJson repositorio = Crear();

        Assert.Empty(repositorio.ObtenerEstadisticasRemotas());
        Assert.Contains(repositorio.ObtenerAdvertenciasCarga(), a => a.Contains(RepositorioEstadisticasGlobalesJson.NombreArchivo));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(Ruta())!, "estadisticas_global.json.corrupto-*"));
        // Y el repositorio sigue funcionando.
        repositorio.ActualizarEstadisticasRemotas(Estadisticas("ALA"));
        Assert.Single(Crear().ObtenerEstadisticasRemotas());
    }

    [Fact]
    public void RegistrosInvalidos_SeOmitenYSeConservaElOriginal()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Ruta())!);
        File.WriteAllText(Ruta(), """
            { "sede": "SJO", "estadisticas": [
              { "codigoSede": "ALA", "fechaActualizacion": "2026-03-01T12:00:00Z",
                "ingresos": [ { "codigoProducto": "P001", "nombreProducto": "Arroz", "unidadesVendidas": 2, "ingresos": 2700 },
                              { "codigoProducto": "P001", "unidadesVendidas": 1, "ingresos": 1 },
                              { "codigoProducto": "P002", "unidadesVendidas": 1, "ingresos": -4 } ],
                "pedidos": [ { "idPedido": "ALA-0001", "destino": "Cartago", "monto": 2700, "tiempoTrasladoMinutos": 20 },
                             { "idPedido": "ALA-0002", "destino": "", "monto": 5, "tiempoTrasladoMinutos": 2 } ] },
              { "codigoSede": "ALA", "ingresos": [], "pedidos": [] },
              { "codigoSede": "SJO", "ingresos": [], "pedidos": [] },
              { "codigoSede": " ", "ingresos": [], "pedidos": [] },
              null,
              { "codigoSede": "LIM", "fechaActualizacion": "2026-03-01T13:00:00Z", "ingresos": [], "pedidos": [] }
            ] }
            """);

        RepositorioEstadisticasGlobalesJson repositorio = Crear();

        EstadisticasSede[] remotas = repositorio.ObtenerEstadisticasRemotas();
        Assert.Equal(new[] { "ALA", "LIM" }, new[] { remotas[0].CodigoSede, remotas[1].CodigoSede });
        Assert.Equal("P001", Assert.Single(remotas[0].ObtenerIngresos()).CodigoProducto);
        Assert.Equal("ALA-0001", Assert.Single(remotas[0].ObtenerPedidosEntregados()).IdPedido);
        Assert.NotEmpty(repositorio.ObtenerAdvertenciasCarga());
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(Ruta())!, "estadisticas_global.json.omitidos-*"));
    }

    [Fact]
    public void ArchivoDeOtraSede_AdvierteSinPerderDatos()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Ruta())!);
        File.WriteAllText(Ruta(), """{ "sede": "LIM", "estadisticas": [ { "codigoSede": "ALA", "ingresos": [], "pedidos": [] } ] }""");

        RepositorioEstadisticasGlobalesJson repositorio = Crear();

        Assert.Single(repositorio.ObtenerEstadisticasRemotas());
        Assert.Contains(repositorio.ObtenerAdvertenciasCarga(), a => a.Contains("LIM"));
    }

    [Fact]
    public void EscrituraFallida_LanzaYRevierteLaMemoria()
    {
        RepositorioEstadisticasGlobalesJson repositorio = Crear();
        repositorio.ActualizarEstadisticasRemotas(Estadisticas("ALA", "P001"));
        // Una carpeta con el nombre del archivo temporal impide escribir (no se puede crear el .tmp).
        Directory.CreateDirectory(Ruta() + ".tmp");

        Assert.Throws<ConviTEC.Core.Persistencia.ErrorPersistenciaException>(() =>
            repositorio.ActualizarEstadisticasRemotas(Estadisticas("ALA", "P002")));

        Assert.True(repositorio.IntentarObtenerEstadisticasRemotas("ALA", out EstadisticasSede? copia));
        Assert.Equal("P001", Assert.Single(copia.ObtenerIngresos()).CodigoProducto);
        Assert.Throws<ConviTEC.Core.Persistencia.ErrorPersistenciaException>(() =>
            repositorio.ActualizarEstadisticasRemotas(Estadisticas("LIM")));
        Assert.False(repositorio.IntentarObtenerEstadisticasRemotas("LIM", out _));
    }

    [Fact]
    public void CodigoDeSedePeligroso_SeRechaza()
    {
        Assert.Throws<ArgumentException>(() => new RepositorioEstadisticasGlobalesJson("../otra", _entorno.Raiz));
        Assert.Throws<ArgumentException>(() => new RepositorioEstadisticasGlobalesJson("SJO", " "));
    }
}

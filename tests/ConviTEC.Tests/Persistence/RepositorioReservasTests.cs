using System;
using System.IO;
using System.Text;
using ConviTEC.Core.Persistencia;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Persistence;

namespace ConviTEC.Tests.Persistence;

public sealed class RepositorioReservasTests : IDisposable
{
    private static readonly DateTime Fecha = new(2026, 11, 7, 12, 0, 0, DateTimeKind.Utc);
    private readonly EntornoPruebasPersistencia _entorno = new();

    public void Dispose() => _entorno.Dispose();

    private static ItemInventario Reservar(ItemInventario item, int unidades)
    {
        var copia = new ItemInventario(item.Producto, item.Cantidad, item.CantidadReservada);
        copia.Reservar(unidades);
        return copia;
    }

    [Fact]
    public void GuardarOperacionReserva_PersisteItemsReservaYMensajeEnUnaEscritura()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        ItemInventario arroz = Reservar(repositorio.ObtenerItem("P001"), 4);
        var reserva = new ReservaInventario("LIM-0001", "LIM", new[] { new LineaReserva("P001", 4) }, Fecha);

        repositorio.GuardarOperacionReserva(new[] { arroz }, reserva, "msg-1");

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();
        Assert.Empty(reiniciado.ObtenerAdvertenciasCarga());
        Assert.Equal(4, reiniciado.ObtenerItem("P001").CantidadReservada);
        Assert.True(reiniciado.IntentarObtenerReserva("lim-0001", out ReservaInventario? cargada));
        Assert.Equal(EstadoReserva.Reservada, cargada.Estado);
        Assert.Equal("LIM", cargada.SedeCoordinadora);
        Assert.Equal(Fecha, cargada.FechaCreacion);
        Assert.Equal(4, cargada.ObtenerLineas()[0].Cantidad);
        Assert.True(reiniciado.FueMensajeProcesado("msg-1"));
        Assert.False(reiniciado.FueMensajeProcesado("msg-2"));
    }

    [Fact]
    public void ReservaActualizadaYLapida_SeReconstruyen()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        var reserva = new ReservaInventario("LIM-0001", "LIM", new[] { new LineaReserva("P001", 2) }, Fecha);
        repositorio.GuardarOperacionReserva(new[] { Reservar(repositorio.ObtenerItem("P001"), 2) }, reserva, null);
        repositorio.GuardarOperacionReserva(Array.Empty<ItemInventario>(), reserva.Liberar(Fecha.AddMinutes(1), "timeout"), null);
        repositorio.GuardarOperacionReserva(Array.Empty<ItemInventario>(), ReservaInventario.CrearLapida("ALA-0009", "ALA", Fecha, null), null);

        ReservaInventario[] reservas = _entorno.CrearRepositorio().ObtenerReservas();

        Assert.Equal(2, reservas.Length);
        Assert.True(reservas[0].EsLapida);
        Assert.Equal(EstadoReserva.Liberada, reservas[1].Estado);
        Assert.Equal("timeout", reservas[1].Motivo);
    }

    [Fact]
    public void RegistrarMensajeProcesado_PersisteYNoDuplica()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.RegistrarMensajeProcesado("m-1");
        repositorio.RegistrarMensajeProcesado("m-1");

        Assert.True(_entorno.CrearRepositorio().FueMensajeProcesado("m-1"));
        Assert.Throws<ArgumentException>(() => repositorio.RegistrarMensajeProcesado(" "));
        Assert.Throws<ArgumentException>(() => repositorio.FueMensajeProcesado(""));
    }

    [Fact]
    public void MemoriaDeMensajes_ConservaSoloLosMasRecientes()
    {
        int total = RepositorioSedeJson.MaximoMensajesProcesados + 5;
        var ids = new StringBuilder();
        for (int i = 0; i < total; i++)
        {
            ids.Append(i == 0 ? "" : ",").Append($"\"m-{i}\"");
        }
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoInventario,
            $$"""{ "sede": "SJO", "items": [], "reservas": [], "mensajesProcesados": [{{ids}}] }""");

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.False(repositorio.FueMensajeProcesado("m-0"));
        Assert.False(repositorio.FueMensajeProcesado("m-4"));
        Assert.True(repositorio.FueMensajeProcesado("m-5"));
        Assert.True(repositorio.FueMensajeProcesado($"m-{total - 1}"));
    }

    [Fact]
    public void ArchivoAnteriorSinReservas_CargaSinAdvertencias()
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoInventario, """
            { "sede": "SJO", "items": [ { "producto": { "codigo": "P001", "nombre": "Arroz", "categoria": "Granos", "precio": 1 }, "cantidad": 3 } ] }
            """);

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Empty(repositorio.ObtenerAdvertenciasCarga());
        Assert.Empty(repositorio.ObtenerReservas());
        Assert.Single(repositorio.ObtenerInventario());
    }

    [Fact]
    public void ReservasInvalidasEnElArchivo_SeOmiten()
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoInventario, """
            { "sede": "SJO", "items": [], "reservas": [
              { "idPedido": "A-1", "sedeCoordinadora": "ALA", "estado": "Reservada", "lineas": [ { "codigoProducto": "P001", "cantidad": 1 } ] },
              { "idPedido": "A-2", "sedeCoordinadora": "ALA", "estado": "Reservada", "lineas": [] },
              { "idPedido": "A-3", "sedeCoordinadora": "ALA", "estado": "Inventado", "lineas": [ { "codigoProducto": "P001", "cantidad": 1 } ] },
              { "idPedido": "A-4", "sedeCoordinadora": "ALA", "estado": "Reservada", "lineas": [ { "codigoProducto": "P001", "cantidad": 0 } ] },
              { "idPedido": "A-1", "sedeCoordinadora": "ALA", "estado": "Liberada", "lineas": [] },
              null
            ] }
            """);

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Single(repositorio.ObtenerReservas());
        Assert.Equal(6, repositorio.ObtenerAdvertenciasCarga().Length); // 5 omitidas + aviso de copia del original.
    }

    [Fact]
    public void FalloAlEscribir_RevierteItemsReservaYMensaje()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        ItemInventario arroz = Reservar(repositorio.ObtenerItem("P001"), 4);
        var reserva = new ReservaInventario("LIM-0001", "LIM", new[] { new LineaReserva("P001", 4) }, Fecha);
        string ruta = _entorno.RutaArchivo("SJO", RepositorioSedeJson.NombreArchivoInventario);

        using (new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<ErrorPersistenciaException>(() => repositorio.GuardarOperacionReserva(new[] { arroz }, reserva, "msg-1"));
            Assert.Throws<ErrorPersistenciaException>(() => repositorio.RegistrarMensajeProcesado("msg-2"));
        }

        Assert.Equal(0, repositorio.ObtenerItem("P001").CantidadReservada);
        Assert.False(repositorio.IntentarObtenerReserva("LIM-0001", out _));
        Assert.False(repositorio.FueMensajeProcesado("msg-1"));
        Assert.False(repositorio.FueMensajeProcesado("msg-2"));
    }

    [Fact]
    public void GuardarOperacionReserva_ArgumentosInvalidos()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        var reserva = new ReservaInventario("LIM-0001", "LIM", new[] { new LineaReserva("P001", 1) }, Fecha);

        Assert.Throws<ArgumentNullException>(() => repositorio.GuardarOperacionReserva(null!, reserva, null));
        Assert.Throws<ArgumentNullException>(() => repositorio.GuardarOperacionReserva(Array.Empty<ItemInventario>(), null!, null));
        Assert.Throws<ArgumentException>(() => repositorio.GuardarOperacionReserva(new ItemInventario[] { null! }, reserva, null));
    }
}

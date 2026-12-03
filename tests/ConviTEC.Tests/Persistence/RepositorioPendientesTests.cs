using System;
using System.IO;
using ConviTEC.Core.Persistencia;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Persistence;

namespace ConviTEC.Tests.Persistence;

/// <summary>
/// Índice propio de pedidos pendientes de entrega (orden de creación): se mantiene al confirmar, cancelar y entregar,
/// se reconstruye al cargar y no se guarda aparte en disco.
/// </summary>
public sealed class RepositorioPendientesTests : IDisposable
{
    private static readonly DateTime Inicio = new(2026, 12, 2, 8, 0, 0);

    private readonly EntornoPruebasPersistencia _entorno = new();

    public void Dispose() => _entorno.Dispose();

    private static Pedido Pendiente(string id, DateTime creacion, string destino = "Heredia")
    {
        var pedido = new Pedido(id, creacion, "SJO", destino);
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1350m, "SJO"));
        pedido.Confirmar();
        return pedido;
    }

    private static string[] Ids(Pedido[] pedidos)
    {
        var ids = new string[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            ids[i] = pedidos[i].Id;
        }
        return ids;
    }

    [Fact]
    public void SinPedidos_NoHayPendientes()
    {
        Assert.Empty(_entorno.CrearRepositorio().ObtenerPedidosPendientes());
    }

    [Fact]
    public void LosPendientesSalenPorOrdenDeCreacion_NoPorId()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.AgregarPedido(Pendiente("SJO-0003", Inicio.AddMinutes(10)));
        repositorio.AgregarPedido(Pendiente("SJO-0001", Inicio.AddMinutes(30)));   // Id menor, creado después.
        repositorio.AgregarPedido(Pendiente("SJO-0002", Inicio.AddMinutes(20)));

        Assert.Equal(new[] { "SJO-0003", "SJO-0002", "SJO-0001" }, Ids(repositorio.ObtenerPedidosPendientes()));
        Assert.Equal(new[] { "SJO-0001", "SJO-0002", "SJO-0003" }, Ids(repositorio.ObtenerPedidos()));   // El historial sigue por Id.
    }

    [Fact]
    public void MismaFechaDeCreacion_DesempataPorId()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.AgregarPedido(Pendiente("SJO-0002", Inicio));
        repositorio.AgregarPedido(Pendiente("SJO-0001", Inicio));

        Assert.Equal(new[] { "SJO-0001", "SJO-0002" }, Ids(repositorio.ObtenerPedidosPendientes()));
    }

    [Fact]
    public void SeMantieneAlConfirmarEntregarYCancelar()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        var reservando = new Pedido("SJO-0001", Inicio, "SJO", "Heredia");
        reservando.AgregarLinea(new LineaPedido("P001", 1, 1350m, "SJO"));
        repositorio.AgregarPedido(reservando);
        Pedido segundo = Pendiente("SJO-0002", Inicio.AddMinutes(5), "Cartago");
        repositorio.AgregarPedido(segundo);
        Assert.Equal(new[] { "SJO-0002" }, Ids(repositorio.ObtenerPedidosPendientes()));   // Reservando no es pendiente.

        reservando.Confirmar();
        repositorio.ActualizarPedido(reservando);
        Assert.Equal(new[] { "SJO-0001", "SJO-0002" }, Ids(repositorio.ObtenerPedidosPendientes()));

        reservando.MarcarEntregado(20, Inicio.AddHours(1));
        repositorio.ActualizarPedido(reservando);
        Assert.Equal(new[] { "SJO-0002" }, Ids(repositorio.ObtenerPedidosPendientes()));   // Entregado sale.

        segundo.Cancelar("Cliente desistió");
        repositorio.ActualizarPedido(segundo);
        Assert.Empty(repositorio.ObtenerPedidosPendientes());                              // Cancelado sale.
        Assert.Equal(2, repositorio.ObtenerPedidos().Length);                              // El historial los conserva.
    }

    [Fact]
    public void SeReconstruyeAlCargarYNoSeGuardaAparteEnDisco()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.AgregarPedido(Pendiente("SJO-0002", Inicio.AddMinutes(20)));
        repositorio.AgregarPedido(Pendiente("SJO-0001", Inicio.AddMinutes(10)));
        Pedido entregado = Pendiente("SJO-0003", Inicio.AddMinutes(5));
        entregado.MarcarEntregado(20, Inicio.AddHours(1));
        repositorio.AgregarPedido(entregado);

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();

        Assert.Equal(new[] { "SJO-0001", "SJO-0002" }, Ids(reiniciado.ObtenerPedidosPendientes()));
        string[] archivos = Directory.GetFiles(Path.GetDirectoryName(_entorno.RutaArchivo("SJO", RepositorioSedeJson.NombreArchivoPedidos))!);
        Assert.DoesNotContain(archivos, a => a.Contains("pendiente", StringComparison.OrdinalIgnoreCase));   // Un solo origen de verdad.
    }

    [Fact]
    public void ArchivoEditadoAMano_NoPuedeDejarUnPendienteDuplicado()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.AgregarPedido(Pendiente("SJO-0001", Inicio));

        Assert.Throws<ConviTEC.DataStructures.Comun.ClaveDuplicadaException>(() => repositorio.AgregarPedido(Pendiente("SJO-0001", Inicio)));
        Assert.Single(repositorio.ObtenerPedidosPendientes());
    }

    [Fact]
    public void FalloAlEscribir_RevierteElIndiceDePendientes()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // El bloqueo exclusivo de archivos solo es obligatorio en Windows.
        }

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        var pedido = new Pedido("SJO-0001", Inicio, "SJO", "Heredia");
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1350m, "SJO"));
        repositorio.AgregarPedido(pedido);
        string ruta = _entorno.RutaArchivo("SJO", RepositorioSedeJson.NombreArchivoPedidos);

        using (new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            pedido.Confirmar();
            Assert.Throws<ErrorPersistenciaException>(() => repositorio.ActualizarPedido(pedido));           // No se pudo guardar:
            Assert.Empty(repositorio.ObtenerPedidosPendientes());                                            // no queda en el índice.

            Assert.Throws<ErrorPersistenciaException>(() => repositorio.AgregarPedido(Pendiente("SJO-0002", Inicio)));
            Assert.Empty(repositorio.ObtenerPedidosPendientes());
        }

        Assert.False(repositorio.IntentarObtenerPedido("SJO-0002", out _));
    }
}

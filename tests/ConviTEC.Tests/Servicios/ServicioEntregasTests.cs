using System;
using System.IO;
using System.Threading.Tasks;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Pedidos;
using ConviTEC.Core.Persistencia;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Tests.Mensajeria;

namespace ConviTEC.Tests.Servicios;

public sealed class ServicioEntregasTests : IAsyncLifetime
{
    private readonly EntornoSedes _entorno = new();
    private SedePrueba _sjo = null!;

    public async Task InitializeAsync()
    {
        _sjo = _entorno.Sede("SJO");
        _entorno.Sede("ALA");
        _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync();
    }

    public Task DisposeAsync()
    {
        _entorno.Dispose();
        return Task.CompletedTask;
    }

    private async Task<Pedido> Registrar(string destino, string producto = "P001", int cantidad = 1)
    {
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(new[] { new LineaSolicitud(producto, cantidad) }, destino);
        Assert.True(resultado.Aceptado, resultado.Mensaje);
        return resultado.Pedido!;
    }

    [Fact]
    public async Task Pendientes_SoloLosPendientesDeEntregaDeLaSede()
    {
        await Registrar("Limón");
        await Registrar("Heredia");
        await _sjo.Pedidos.RegistrarPedidoAsync(new[] { new LineaSolicitud("P001", 1) }, "Cañas"); // Cancelado.

        Pedido[] pendientes = _sjo.Entregas.ObtenerPendientes();

        Assert.Equal(2, pendientes.Length);
        Assert.All(pendientes, p => Assert.Equal(EstadoPedido.PendienteEntrega, p.Estado));
    }

    [Fact]
    public async Task CalcularSiguiente_NoModificaNada()
    {
        await Registrar("Limón");
        Pedido heredia = await Registrar("Heredia");

        SiguienteEntrega siguiente = _sjo.Entregas.CalcularSiguienteEntrega();

        Assert.Equal("Heredia", siguiente.Parada!.Destino);
        Assert.Equal(EstadoPedido.PendienteEntrega, heredia.Estado);
        Assert.Empty(_sjo.Repositorio.ObtenerVentas());
        Assert.Equal(220, _sjo.Entregas.PlanificarRecorrido().TiempoTotalMinutos); // SJO→Heredia 20 + Heredia→Limón 200.
    }

    [Fact]
    public async Task PasoAPaso_EntregaUnaParadaALaVezYGeneraSusVentas()
    {
        Pedido limon = await Registrar("Limón");
        Pedido heredia = await Registrar("Heredia", cantidad: 2);
        DateTime salida = DateTime.Now.AddMinutes(1);

        ResultadoEntregas primera = _sjo.Entregas.EjecutarSiguienteEntrega(salida);

        Assert.Equal("Heredia", primera.UbicacionFinal);
        Assert.Equal(EstadoPedido.Entregado, heredia.Estado);
        Assert.Equal(20, heredia.TiempoTrasladoMinutos);
        Assert.Equal(salida.AddMinutes(20), heredia.FechaEntrega);
        Venta venta = Assert.Single(primera.ObtenerVentas());
        Assert.Equal(heredia.Id, venta.IdPedido);
        Assert.Equal(2700m, venta.MontoTotal);
        Assert.Equal(EstadoPedido.PendienteEntrega, limon.Estado);

        ResultadoEntregas segunda = _sjo.Entregas.EjecutarSiguienteEntrega(salida, primera.UbicacionFinal, primera.TiempoTotalMinutos);

        Assert.Equal("Limón", segunda.UbicacionFinal);
        Assert.Equal(200, limon.TiempoTrasladoMinutos);          // Tramo Heredia → Limón.
        Assert.Equal(salida.AddMinutes(220), limon.FechaEntrega); // Llega al minuto 220.

        ResultadoEntregas tercera = _sjo.Entregas.EjecutarSiguienteEntrega(salida, segunda.UbicacionFinal, segunda.TiempoTotalMinutos);
        Assert.False(tercera.HuboEntregas);
        Assert.Equal(2, _sjo.Repositorio.ObtenerVentas().Length);
    }

    [Fact]
    public async Task RecorridoCompleto_EntregaTodoAgrupandoDestinosYPersiste()
    {
        await Registrar("Limón");
        await Registrar("Heredia");
        await Registrar("heredia");
        await Registrar("Cartago");
        DateTime salida = DateTime.Now.AddMinutes(1);

        ResultadoEntregas resultado = _sjo.Entregas.EjecutarRecorridoCompleto(salida);

        ParadaEntrega[] paradas = resultado.ObtenerParadas();
        Assert.Equal(3, paradas.Length);                     // Heredia (2 pedidos), Cartago, Limón.
        Assert.Equal(2, paradas[0].CantidadPedidos);
        Assert.Equal(4, resultado.ObtenerVentas().Length);
        Assert.Equal(20 + 65 + 135, resultado.TiempoTotalMinutos);
        Assert.Equal("Limón", resultado.UbicacionFinal);
        Assert.Empty(_sjo.Entregas.ObtenerPendientes());

        SedePrueba reiniciada = _entorno.Reiniciar("SJO");
        Assert.Equal(4, reiniciada.Repositorio.ObtenerVentas().Length);
        Assert.All(reiniciada.Repositorio.ObtenerPedidos(), p => Assert.Equal(EstadoPedido.Entregado, p.Estado));
    }

    [Fact]
    public async Task VentaDeUnPedidoPartido_CombinaLasLineasDelMismoProducto()
    {
        Pedido pedido = await Registrar("Heredia", cantidad: 15); // 10 de SJO + 5 de ALA.
        Assert.Equal(2, pedido.CantidadLineas);

        Venta venta = Assert.Single(_sjo.Entregas.EjecutarRecorridoCompleto(DateTime.Now.AddMinutes(1)).ObtenerVentas());

        LineaVenta linea = Assert.Single(venta.ObtenerLineas());
        Assert.Equal("Arroz", linea.NombreProducto);
        Assert.Equal(15, linea.Cantidad);
        Assert.Equal(15 * 1350m, venta.MontoTotal);
        Assert.Equal("SJO", venta.CodigoSede);
    }

    [Fact]
    public void SinPendientes_NoHayEntregas()
    {
        ResultadoEntregas resultado = _sjo.Entregas.EjecutarRecorridoCompleto(DateTime.Now);

        Assert.False(resultado.HuboEntregas);
        Assert.Equal("San José", resultado.UbicacionFinal);
        Assert.Equal(EstadoSiguienteEntrega.SinPendientes, _sjo.Entregas.CalcularSiguienteEntrega().Estado);
    }

    [Fact]
    public async Task PendienteConDestinoQueYaNoExiste_SeInformaYSigueSinEntregar()
    {
        await Registrar("Heredia");
        var huerfano = new Pedido("SJO-0900", DateTime.Now, "SJO", "Narnia");
        huerfano.AgregarLinea(new LineaPedido("P001", 1, 1350m, "SJO"));
        huerfano.Confirmar();
        _sjo.Repositorio.AgregarPedido(huerfano);

        ResultadoEntregas resultado = _sjo.Entregas.EjecutarRecorridoCompleto(DateTime.Now.AddMinutes(1));

        Assert.Single(resultado.ObtenerParadas());
        Assert.Equal("SJO-0900", Assert.Single(resultado.ObtenerNoEntregables()).Pedido.Id);
        Assert.Equal(EstadoPedido.PendienteEntrega, _sjo.Repositorio.ObtenerPedido("SJO-0900").Estado);
    }

    [Fact]
    public async Task FechaDeSalidaAnteriorALaCreacion_NoEntregaNada()
    {
        Pedido pedido = await Registrar("Heredia");

        // El pedido se creó después de esa salida: no entra y espera a la siguiente.
        ResultadoEntregas resultado = _sjo.Entregas.EjecutarRecorridoCompleto(DateTime.Now.AddDays(-1));

        Assert.False(resultado.HuboEntregas);
        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);
        Assert.Empty(_sjo.Repositorio.ObtenerVentas());
    }

    // ---------------- Salidas diarias: solo entran los pedidos creados ANTES de la hora de la salida ----------------

    [Fact]
    public async Task PedidoCreadoDespuesDeLaSalida_NoEntraYEntraEnLaSiguiente()
    {
        Pedido antes = await Registrar("Heredia");
        await Task.Delay(30);   // Garantiza que el segundo pedido se cree después.
        Pedido despues = await Registrar("Cartago");

        // Salida intermedia: justo entre ambas creaciones. El segundo pedido es posterior y no entra.
        DateTime corte = antes.FechaCreacion + (despues.FechaCreacion - antes.FechaCreacion) / 2;
        DateTime salidaSiguiente = despues.FechaCreacion.AddMinutes(5);
        Assert.Equal(new[] { antes.Id }, IdsDe(_sjo.Entregas.ObtenerPendientesParaSalida(corte)));
        Assert.Equal(1, _sjo.Entregas.ContarPendientesPosterioresASalida(corte));
        Assert.Equal(new[] { antes.Id, despues.Id }, IdsDe(_sjo.Entregas.ObtenerPendientesParaSalida(salidaSiguiente)));

        ResultadoEntregas primera = _sjo.Entregas.EjecutarRecorridoCompleto(corte);
        Assert.Equal(EstadoPedido.Entregado, antes.Estado);
        Assert.Equal(EstadoPedido.PendienteEntrega, despues.Estado);   // Espera a la siguiente salida.
        Assert.Equal(corte.AddMinutes(20), antes.FechaEntrega);        // Salida + 20 min (San José → Heredia).
        Assert.Single(primera.ObtenerVentas());

        ResultadoEntregas segunda = _sjo.Entregas.EjecutarRecorridoCompleto(salidaSiguiente);
        Assert.Equal(EstadoPedido.Entregado, despues.Estado);
        Assert.Equal(salidaSiguiente.AddMinutes(45), despues.FechaEntrega); // San José → Cartago 45 min.
        Assert.Single(segunda.ObtenerVentas());
    }

    [Fact]
    public async Task PedidoCreadoExactamenteALaHoraDeSalida_NoEntra()
    {
        Pedido pedido = await Registrar("Heredia");

        Assert.Empty(_sjo.Entregas.ObtenerPendientesParaSalida(pedido.FechaCreacion));   // "Antes de" es estricto.
        Assert.Single(_sjo.Entregas.ObtenerPendientesParaSalida(pedido.FechaCreacion.AddTicks(1)));
    }

    [Fact]
    public async Task PasoAPaso_ConSalidaProgramada_LasFechasDeEntregaSonSalidaMasAcumulado()
    {
        Pedido heredia = await Registrar("Heredia");
        Pedido limon = await Registrar("Limón");
        DateTime salida = DateTime.Today.AddDays(1).AddHours(11);   // 11:00 de mañana.

        ResultadoEntregas primera = _sjo.Entregas.EjecutarSiguienteEntrega(salida);
        ResultadoEntregas segunda = _sjo.Entregas.EjecutarSiguienteEntrega(salida, primera.UbicacionFinal, primera.TiempoTotalMinutos);

        Assert.Equal(salida.AddMinutes(20), heredia.FechaEntrega);        // 11:20.
        Assert.Equal(salida.AddMinutes(220), limon.FechaEntrega);         // 11:00 + 20 + 200 = 14:40.
        Assert.Equal(20, heredia.TiempoTrasladoMinutos);
        Assert.Equal(200, limon.TiempoTrasladoMinutos);                   // Tramo, no acumulado.
        Assert.Equal(220, segunda.TiempoTotalMinutos);
    }

    private static string[] IdsDe(Pedido[] pedidos)
    {
        var ids = new string[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            ids[i] = pedidos[i].Id;
        }
        return ids;
    }

    [Fact]
    public async Task FalloAlGuardarLaEntrega_LosPedidosNoGuardadosSiguenPendientesEnMemoriaYSePuedeReintentar()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // El bloqueo exclusivo de archivos solo es obligatorio en Windows.
        }

        Pedido heredia = await Registrar("Heredia");
        Pedido limon = await Registrar("Limón");
        DateTime salida = DateTime.Now.AddMinutes(1);
        string ruta = Path.Combine(_entorno.Raiz, "SJO", "pedidos.json");

        using (new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<ErrorPersistenciaException>(() => _sjo.Entregas.EjecutarRecorridoCompleto(salida));
        }

        // Memoria == disco: nada quedó entregado, ni en los objetos ni en el repositorio, ni hay ventas.
        Assert.Equal(EstadoPedido.PendienteEntrega, heredia.Estado);
        Assert.Equal(EstadoPedido.PendienteEntrega, limon.Estado);
        Assert.Null(heredia.FechaEntrega);
        Assert.Null(limon.TiempoTrasladoMinutos);
        Assert.Equal(2, _sjo.Entregas.ObtenerPendientes().Length);
        Assert.Empty(_sjo.Repositorio.ObtenerVentas());
        Assert.All(_entorno.Reiniciar("SJO").Repositorio.ObtenerPedidos(), p => Assert.Equal(EstadoPedido.PendienteEntrega, p.Estado));

        // Con el archivo disponible, el mismo recorrido se puede ejecutar.
        ResultadoEntregas reintento = _sjo.Entregas.EjecutarRecorridoCompleto(salida);
        Assert.True(reintento.HuboEntregas);
        Assert.Equal(2, reintento.ObtenerVentas().Length);
        Assert.Equal(EstadoPedido.Entregado, _sjo.Repositorio.ObtenerPedido(heredia.Id).Estado);
    }

    [Fact]
    public async Task RegistrarVentasFaltantes_CompletaLasDePedidosEntregadosSinVenta()
    {
        Pedido pedido = await Registrar("Heredia");
        pedido.MarcarEntregado(20, DateTime.Now.AddMinutes(30)); // Simula caída entre guardar el pedido y su venta.
        _sjo.Repositorio.ActualizarPedido(pedido);

        Assert.Equal(1, _sjo.Entregas.RegistrarVentasFaltantes());
        Assert.Equal(0, _sjo.Entregas.RegistrarVentasFaltantes());
        Assert.Equal(pedido.Id, Assert.Single(_sjo.Repositorio.ObtenerVentas()).IdPedido);
    }
}

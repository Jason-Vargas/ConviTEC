using System;
using System.IO;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Pedidos;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Reservas;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Tests.Mensajeria;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConviTEC.Tests.Servicios;

/// <summary>Registro de pedidos de punta a punta sobre el bus simulado (sin RabbitMQ).</summary>
public sealed class ServicioPedidosTests : IAsyncLifetime
{
    private readonly EntornoSedes _entorno = new();
    private SedePrueba _sjo = null!;
    private SedePrueba _ala = null!;
    private SedePrueba _lim = null!;

    public async Task InitializeAsync()
    {
        _sjo = _entorno.Sede("SJO");
        _ala = _entorno.Sede("ALA");
        _lim = _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync(); // Cada sede conoce el inventario de las demás.
    }

    public Task DisposeAsync()
    {
        _entorno.Dispose();
        return Task.CompletedTask;
    }

    private static LineaSolicitud[] Pedir(params (string Codigo, int Cantidad)[] lineas)
    {
        var resultado = new LineaSolicitud[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            resultado[i] = new LineaSolicitud(lineas[i].Codigo, lineas[i].Cantidad);
        }
        return resultado;
    }

    // ---------------- Pedidos aceptados ----------------

    [Fact]
    public async Task PedidoSoloLocal_SeAceptaSinMensajesDeReservaYDescuentaStock()
    {
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 3)), "heredia");

        Assert.True(resultado.Aceptado, resultado.Mensaje);
        Pedido pedido = resultado.Pedido!;
        Assert.Equal("SJO-0001", pedido.Id);
        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);
        Assert.Equal("Heredia", pedido.DestinoEntrega);
        Assert.Equal(new[] { "SJO" }, pedido.ObtenerSedesParticipantes());
        Assert.Equal(4050m, pedido.MontoTotal);
        Assert.Equal(7, _sjo.Cantidad("P001"));
        Assert.Equal(0, _sjo.Reservada("P001"));
        Assert.Equal(0, _entorno.Red.Contar(TipoMensaje.SolicitudReserva));
        Assert.Equal(EstadoPedido.PendienteEntrega, _entorno.Reiniciar("SJO").Repositorio.ObtenerPedido("SJO-0001").Estado);
    }

    [Fact]
    public async Task ProductoQueSoloTieneOtraSede_SeReservaYConfirmaEnElla()
    {
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P003", 2)), "Cartago");

        Assert.True(resultado.Aceptado, resultado.Mensaje);
        LineaPedido linea = Assert.Single(resultado.Pedido!.ObtenerDetalle());
        Assert.Equal("LIM", linea.SedeOrigen);
        Assert.Equal(1800m, linea.PrecioUnitario);
        Assert.Equal(2, _lim.Cantidad("P003"));
        Assert.Equal(0, _lim.Reservada("P003"));
        Assert.True(_sjo.Repositorio.IntentarObtenerInventarioRemoto("LIM", out InventarioRemoto? copia));
        Assert.Equal(2, copia.DisponibleDe("P003")); // La copia de SJO se actualizó por la difusión de LIM.
    }

    [Fact]
    public async Task CantidadMayorQueLaLocal_SeParteEntreSedes()
    {
        // SJO tiene 10; faltan 5. ALA y LIM tienen 10 cada una (empate) → se elige ALA por código.
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 15), ("P003", 1)), "Heredia");

        Assert.True(resultado.Aceptado, resultado.Mensaje);
        LineaPedido[] lineas = resultado.Pedido!.ObtenerDetalle();
        Assert.Equal(3, lineas.Length);
        Assert.Equal(("P001", 10, "SJO"), (lineas[0].CodigoProducto, lineas[0].Cantidad, lineas[0].SedeOrigen));
        Assert.Equal(("P001", 5, "ALA"), (lineas[1].CodigoProducto, lineas[1].Cantidad, lineas[1].SedeOrigen));
        Assert.Equal(("P003", 1, "LIM"), (lineas[2].CodigoProducto, lineas[2].Cantidad, lineas[2].SedeOrigen));
        Assert.Equal(new[] { "SJO", "ALA", "LIM" }, resultado.Pedido.ObtenerSedesParticipantes());
        Assert.Equal(0, _sjo.Cantidad("P001"));
        Assert.Equal(5, _ala.Cantidad("P001"));
        Assert.Equal(10, _lim.Cantidad("P001"));
    }

    [Fact]
    public async Task ProductosRepetidos_SeCombinanEnUnaLinea()
    {
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 2), (" p001 ", 3)), "Heredia");

        LineaPedido linea = Assert.Single(resultado.Pedido!.ObtenerDetalle());
        Assert.Equal(5, linea.Cantidad);
    }

    // ---------------- Pedidos rechazados ----------------

    [Fact]
    public async Task StockInsuficienteGlobal_SeRechazaSinReservarNada()
    {
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 2), ("P002", 100)), "Heredia");

        Assert.False(resultado.Aceptado);
        Pedido pedido = resultado.Pedido!;
        Assert.Equal(EstadoPedido.Cancelado, pedido.Estado);
        Assert.Contains("insuficiente", pedido.MotivoRechazo);
        Assert.Contains("P002", pedido.MotivoRechazo);
        Assert.Contains("hay 15", pedido.MotivoRechazo);
        Assert.Equal(0, _entorno.Red.Contar(TipoMensaje.SolicitudReserva));
        Assert.Equal(0, _sjo.Reservada("P001"));
        Assert.Equal(10, _sjo.Cantidad("P001"));
        Assert.Equal(EstadoPedido.Cancelado, _sjo.Repositorio.ObtenerPedido(pedido.Id).Estado); // Queda en el historial.
    }

    [Fact]
    public async Task DestinoInalcanzable_SeRechazaExplicandoLaComponenteYSinReservas()
    {
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 2)), "Cañas");

        Assert.False(resultado.Aceptado);
        Assert.Equal(EstadoPedido.Cancelado, resultado.Pedido!.Estado);
        Assert.Contains("no es alcanzable", resultado.Pedido.MotivoRechazo);
        Assert.Equal(0, _sjo.Reservada("P001"));
        Assert.Empty(_sjo.Repositorio.ObtenerReservas());
    }

    [Fact]
    public async Task DesdeLiberia_SoloSePuedeEntregarEnSuComponente()
    {
        SedePrueba lib = _entorno.Sede("LIB");
        await lib.Procesador.SincronizarAsync();

        ResultadoRegistroPedido resultado = await lib.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 1)), "San José");

        Assert.False(resultado.Aceptado);
        Assert.Contains("Liberia solo puede entregar en su componente: Liberia, Cañas", resultado.Pedido!.MotivoRechazo);
    }

    /// <summary>Registra un producto que SOLO tiene la sede indicada (para saber con certeza quién debe descontar).</summary>
    private static async Task<Producto> RegistrarProductoExclusivo(SedePrueba sede, string codigo, int cantidad)
    {
        var producto = new Producto(codigo, $"Producto {codigo}", "Solo en una sede", "Pruebas", 1000m);
        await sede.Inventario.RegistrarProductoNuevoAsync(producto, cantidad);
        return producto;
    }

    // ---------------- Abastecimiento desde el inventario GLOBAL (la red solo limita el DESTINO) ----------------

    [Fact]
    public async Task SedeAislada_AbasteceAOtrasSedes_ALAConDestinoHeredia_TomaStockDeLiberia()
    {
        SedePrueba lib = _entorno.Sede("LIB");
        await RegistrarProductoExclusivo(lib, "N100", 10); // Como P013: solo Liberia lo tiene.
        await _entorno.SincronizarTodasAsync();

        ResultadoRegistroPedido resultado = await _ala.Pedidos.RegistrarPedidoAsync(Pedir(("N100", 3)), "Heredia");

        Assert.True(resultado.Aceptado, resultado.Mensaje);
        LineaPedido linea = Assert.Single(resultado.Pedido!.ObtenerDetalle());
        Assert.Equal("LIB", linea.SedeOrigen);
        Assert.Equal(new[] { "LIB" }, resultado.Pedido.ObtenerSedesParticipantes());
        Assert.Equal(7, lib.Cantidad("N100"));       // Liberia descuenta.
        Assert.Equal(0, lib.Reservada("N100"));
        Assert.False(_ala.Repositorio.IntentarObtenerItem("N100", out _)); // El destino/receptora no suma inventario.
        Assert.Equal(EstadoPedido.PendienteEntrega, _ala.Repositorio.ObtenerPedido(resultado.Pedido.Id).Estado);
    }

    [Fact]
    public async Task DesdeLiberia_SePuedeAbastecerDeSedesDeOtraComponente_YEntregarEnCanas()
    {
        SedePrueba lib = _entorno.Sede("LIB");
        await RegistrarProductoExclusivo(_sjo, "N200", 18); // Como P015: solo San José lo tiene.
        await _entorno.SincronizarTodasAsync();

        ResultadoRegistroPedido resultado = await lib.Pedidos.RegistrarPedidoAsync(Pedir(("N200", 2)), "Cañas");

        Assert.True(resultado.Aceptado, resultado.Mensaje);
        Assert.Equal("SJO", Assert.Single(resultado.Pedido!.ObtenerDetalle()).SedeOrigen);
        Assert.Equal(16, _sjo.Cantidad("N200"));     // San José descuenta.
        Assert.Equal(0, _sjo.Reservada("N200"));
        Assert.False(lib.Repositorio.IntentarObtenerItem("N200", out _)); // Liberia (receptora) no suma nada.

        // Los vehículos de Liberia sí entregan en su componente, y la venta queda registrada en LIB (la receptora).
        ResultadoEntregas entrega = lib.Entregas.EjecutarRecorridoCompleto(DateTime.Now.AddMinutes(1));
        Venta venta = Assert.Single(entrega.ObtenerVentas());
        Assert.Equal(resultado.Pedido.Id, venta.IdPedido);
        Assert.Equal(2000m, venta.MontoTotal);
        Assert.Equal(65, entrega.TiempoTotalMinutos); // Liberia → Cañas.
        Assert.Single(lib.Repositorio.ObtenerVentas());
        Assert.Empty(_sjo.Repositorio.ObtenerVentas());
        Assert.False(lib.Repositorio.IntentarObtenerItem("N200", out _)); // Tampoco al entregar.
        Assert.Equal(16, _sjo.Cantidad("N200"));
    }

    [Fact]
    public async Task DesdeLiberia_ConDestinoLimon_SigueRechazadoPorDestinoInalcanzable_AunqueHayaStock()
    {
        SedePrueba lib = _entorno.Sede("LIB");
        await lib.Procesador.SincronizarAsync();

        ResultadoRegistroPedido resultado = await lib.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 1)), "Limón");

        Assert.False(resultado.Aceptado);
        Assert.Contains("Liberia solo puede entregar en su componente: Liberia, Cañas", resultado.Pedido!.MotivoRechazo);
        Assert.Equal(10, _sjo.Cantidad("P001")); // Nadie reservó ni descontó.
        Assert.Equal(0, _entorno.Red.Contar(TipoMensaje.SolicitudReserva));
    }

    [Fact]
    public async Task PedidoQueNoAlcanzaEnElInventarioGlobal_ExplicaCuantoHayEnTotal()
    {
        SedePrueba lib = _entorno.Sede("LIB");
        await lib.Procesador.SincronizarAsync();

        ResultadoRegistroPedido resultado = await lib.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 31)), "Cañas"); // Hay 30 en total.

        Assert.False(resultado.Aceptado);
        Assert.Contains("se piden 31, hay 30 disponibles en las demás sedes y la local", resultado.Pedido!.MotivoRechazo);
    }

    [Fact]
    public async Task FalloAlGuardarLaCancelacion_ElPedidoSigueReservandoEnMemoria()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // El bloqueo exclusivo de archivos solo es obligatorio en Windows.
        }

        // Un pedido que quedó a medio reservar (la sede se cayó); al volver, la recuperación lo cancelaría.
        var huerfano = new Pedido(_sjo.Repositorio.GenerarIdPedido(), DateTime.Now, "SJO", "Heredia");
        huerfano.AgregarLinea(new LineaPedido("P001", 1, 1350m, "SJO"));
        _sjo.Repositorio.AgregarPedido(huerfano);
        string ruta = Path.Combine(_entorno.Raiz, "SJO", "pedidos.json");

        using (new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.ThrowsAsync<ErrorPersistenciaException>(() => _sjo.Pedidos.RecuperarAsync());
        }

        Assert.Equal(EstadoPedido.Reservando, huerfano.Estado);   // No se guardó, así que en memoria tampoco cambió.
        Assert.Null(huerfano.MotivoRechazo);
        Assert.Equal(EstadoPedido.Reservando, _entorno.Reiniciar("SJO").Repositorio.ObtenerPedido(huerfano.Id).Estado);

        ResultadoRecuperacion luego = await _sjo.Pedidos.RecuperarAsync();   // Con el archivo disponible, ahora sí.
        Assert.Equal(1, luego.PedidosCancelados);
        Assert.Equal(EstadoPedido.Cancelado, huerfano.Estado);
    }

    [Fact]
    public async Task ReservaRemotaRechazada_PorCopiaDesactualizada_LiberaTodo()
    {
        // LIM aparta sus 4 P003 sin poder avisar (broker caído para LIM): la copia de SJO sigue diciendo 4.
        _lim.Bus.EstaConectado = false;
        await _lim.Participante.ReservarAsync("ALA-0099", "ALA", new[] { new LineaSolicitadaCarga { CodigoProducto = "P003", Cantidad = 4 } }, null);
        _lim.Bus.EstaConectado = true;

        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 5), ("P003", 2)), "Heredia");

        Assert.False(resultado.Aceptado);
        Assert.Equal(EstadoPedido.Cancelado, resultado.Pedido!.Estado);
        Assert.Contains("LIM", resultado.Pedido.MotivoRechazo);
        Assert.Equal(0, _sjo.Reservada("P001")); // Lo reservado en SJO se liberó.
        Assert.Equal(10, _sjo.Cantidad("P001"));
        Assert.Equal(4, _lim.Reservada("P003")); // Solo queda la reserva ajena de ALA-0099.
    }

    [Fact]
    public async Task SedeRemotaQueNoResponde_SeCancelaYLiberaYAlVolverNoQuedaNadaReservado()
    {
        var coordinadorRapido = new CoordinadorReservas(_sjo.Bus, _sjo.Participante, _sjo.Gestor, EntornoSedes.PlazoCorto,
            NullLogger<CoordinadorReservas>.Instance);
        ServicioPedidos pedidos = _sjo.CrearServicioPedidos(coordinadorRapido);
        _lim.Bus.DetenerRecepcion();

        ResultadoRegistroPedido resultado = await pedidos.RegistrarPedidoAsync(Pedir(("P001", 2), ("P003", 1)), "Heredia");

        Assert.False(resultado.Aceptado);
        Assert.Contains("no respondió", resultado.Pedido!.MotivoRechazo);
        Assert.Equal(0, _sjo.Reservada("P001"));

        await _lim.Bus.ReanudarRecepcionAsync();
        Assert.Equal(0, _lim.Reservada("P003"));
        Assert.Equal(4, _lim.Cantidad("P003"));
    }

    [Fact]
    public async Task EntradaInvalida_ReportaTodosLosErroresSinCrearPedido()
    {
        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(new[]
        {
            new LineaSolicitud("P001", 0),
            new LineaSolicitud("P999", 1),
            new LineaSolicitud(" ", 1),
            null!,
        }, "Narnia");

        Assert.False(resultado.Aceptado);
        Assert.Null(resultado.Pedido);
        Assert.Equal(5, resultado.ObtenerErrores().Length);
        Assert.Contains(resultado.ObtenerErrores(), e => e.Contains("Narnia"));
        Assert.Contains(resultado.ObtenerErrores(), e => e.Contains("P999"));
        Assert.Equal("SJO-0001", _sjo.Repositorio.GenerarIdPedido()); // No se consumió ningún Id.
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task SinLineasOSinDestino_EsInvalido(string? destino)
    {
        Assert.False((await _sjo.Pedidos.RegistrarPedidoAsync(Array.Empty<LineaSolicitud>(), "Heredia")).Aceptado);
        Assert.False((await _sjo.Pedidos.RegistrarPedidoAsync(null!, "Heredia")).Aceptado);
        ResultadoRegistroPedido sinDestino = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P001", 1)), destino!);
        Assert.False(sinDestino.Aceptado);
        Assert.Contains(sinDestino.ObtenerErrores(), e => e.Contains("destino"));
    }

    // ---------------- Recuperación ----------------

    [Fact]
    public async Task ConfirmacionQueNoSePudoEnviar_SeReenviaAlRecuperar()
    {
        _sjo.Bus.FallarPublicacionSi = mensaje => mensaje.Tipo == TipoMensaje.ConfirmarReserva;

        ResultadoRegistroPedido resultado = await _sjo.Pedidos.RegistrarPedidoAsync(Pedir(("P003", 1)), "Heredia");

        Assert.True(resultado.Aceptado);
        Assert.Contains("LIM", Assert.Single(resultado.ObtenerAdvertencias()));
        Assert.Equal(1, _lim.Reservada("P003")); // Reservado pero aún no descontado.

        _sjo.Bus.FallarPublicacionSi = null;
        ResultadoRecuperacion recuperacion = await _sjo.Pedidos.RecuperarAsync();

        Assert.Equal(1, recuperacion.ConfirmacionesReenviadas);
        Assert.Equal(3, _lim.Cantidad("P003"));
        Assert.Equal(0, _lim.Reservada("P003"));
        await _sjo.Pedidos.RecuperarAsync(); // Reenviar otra vez no descuenta de nuevo (idempotente).
        Assert.Equal(3, _lim.Cantidad("P003"));
    }

    [Fact]
    public async Task PedidoAMedioReservar_TrasReinicio_SeCancelaYLiberaSusReservas()
    {
        // Situación tras una caída: LIM reservó y SJO guardó el pedido en Reservando, pero nunca terminó.
        await _lim.Participante.ReservarAsync("SJO-0050", "SJO",
            new[] { new LineaSolicitadaCarga { CodigoProducto = "P003", Cantidad = 2 } }, null);
        var pedido = new Pedido("SJO-0050", DateTime.Now, "SJO", "Heredia");
        pedido.AgregarLinea(new LineaPedido("P003", 2, 1800m, "LIM"));
        _sjo.Repositorio.AgregarPedido(pedido);

        ResultadoRecuperacion recuperacion = await _sjo.Pedidos.RecuperarAsync();

        Assert.Equal(1, recuperacion.PedidosCancelados);
        Pedido recuperado = _sjo.Repositorio.ObtenerPedido("SJO-0050");
        Assert.Equal(EstadoPedido.Cancelado, recuperado.Estado);
        Assert.Equal(ServicioPedidos.MotivoInterrumpido, recuperado.MotivoRechazo);
        Assert.Equal(0, _lim.Reservada("P003"));
    }
}

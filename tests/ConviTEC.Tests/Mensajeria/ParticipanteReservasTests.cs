using System;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Core.Reservas;
using ConviTEC.Domain.Inventarios;

namespace ConviTEC.Tests.Mensajeria;

public sealed class ParticipanteReservasTests : IDisposable
{
    private readonly EntornoSedes _entorno = new();
    private readonly SedePrueba _lim;

    public ParticipanteReservasTests()
    {
        _lim = _entorno.Sede("LIM");
    }

    public void Dispose() => _entorno.Dispose();

    private static LineaSolicitadaCarga?[] Lineas(params (string Codigo, int Cantidad)[] lineas)
    {
        var resultado = new LineaSolicitadaCarga?[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            resultado[i] = new LineaSolicitadaCarga { CodigoProducto = lineas[i].Codigo, Cantidad = lineas[i].Cantidad };
        }
        return resultado;
    }

    // ---------------- Fase 1: reservar ----------------

    [Fact]
    public async Task Reservar_ConStock_ApartaSinDescontarYGuardaLaReserva()
    {
        RespuestaReservaCarga respuesta = await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4), ("p003", 1)), "m-1");

        Assert.True(respuesta.Aceptada);
        Assert.Equal("SJO-0001", respuesta.IdPedido);
        Assert.Equal(4, respuesta.Lineas[0]!.CantidadReservada);
        Assert.Equal(6, respuesta.Lineas[0]!.CantidadDisponible);
        Assert.Equal(10, _lim.Cantidad("P001"));
        Assert.Equal(4, _lim.Reservada("P001"));
        Assert.Equal(1, _lim.Reservada("P003"));

        Assert.True(_lim.Repositorio.IntentarObtenerReserva("SJO-0001", out ReservaInventario? reserva));
        Assert.Equal(EstadoReserva.Reservada, reserva.Estado);
        Assert.Equal("SJO", reserva.SedeCoordinadora);
        Assert.True(_lim.Repositorio.FueMensajeProcesado("m-1"));
    }

    [Fact]
    public async Task Reservar_StockInsuficiente_RechazaTodoSinApartarNada()
    {
        RespuestaReservaCarga respuesta = await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 3), ("P002", 6)), "m-1");

        Assert.False(respuesta.Aceptada);
        Assert.Contains("P002", respuesta.Motivo);
        Assert.Equal(5, respuesta.Lineas[1]!.CantidadDisponible);
        Assert.Equal(0, respuesta.Lineas[0]!.CantidadReservada);
        Assert.Equal(0, _lim.Reservada("P001")); // Todo o nada: tampoco se apartó P001.
        Assert.False(_lim.Repositorio.IntentarObtenerReserva("SJO-0001", out _));
    }

    [Fact]
    public async Task Reservar_ProductoQueNoSeVendeEnLaSede_Rechaza()
    {
        SedePrueba sjo = _entorno.Sede("SJO");

        RespuestaReservaCarga respuesta = await sjo.Participante.ReservarAsync("LIM-0001", "LIM", Lineas(("P003", 1)), null);

        Assert.False(respuesta.Aceptada);
        Assert.Contains("no se vende", respuesta.Motivo);
    }

    [Theory]
    [InlineData("", "SJO", "P001", 1)]
    [InlineData("SJO-1", "", "P001", 1)]
    [InlineData("SJO-1", "SJO", "", 1)]
    [InlineData("SJO-1", "SJO", "P001", 0)]
    [InlineData("SJO-1", "SJO", "P001", -3)]
    public async Task Reservar_SolicitudInvalida_RespondeRechazoSinExcepcion(string pedido, string coordinadora, string producto, int cantidad)
    {
        RespuestaReservaCarga respuesta = await _lim.Participante.ReservarAsync(pedido, coordinadora, Lineas((producto, cantidad)), null);

        Assert.False(respuesta.Aceptada);
        Assert.StartsWith("Solicitud inválida", respuesta.Motivo);
        Assert.Equal(0, _lim.Reservada("P001"));
    }

    [Fact]
    public async Task Reservar_SinLineasOProductoRepetido_Rechaza()
    {
        Assert.False((await _lim.Participante.ReservarAsync("SJO-1", "SJO", null, null)).Aceptada);
        Assert.False((await _lim.Participante.ReservarAsync("SJO-1", "SJO", Array.Empty<LineaSolicitadaCarga?>(), null)).Aceptada);
        Assert.False((await _lim.Participante.ReservarAsync("SJO-1", "SJO", Lineas(("P001", 1), ("p001", 2)), null)).Aceptada);
        Assert.False((await _lim.Participante.ReservarAsync("SJO-1", "SJO", new LineaSolicitadaCarga?[] { null }, null)).Aceptada);
    }

    [Fact]
    public async Task Reservar_MismoPedidoDosVeces_NoDuplicaYRespondeIgual()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), "m-1");
        RespuestaReservaCarga repetida = await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), "m-2");

        Assert.True(repetida.Aceptada);
        Assert.Equal(4, repetida.Lineas[0]!.CantidadReservada);
        Assert.Equal(4, _lim.Reservada("P001")); // No se apartó dos veces.
    }

    [Fact]
    public async Task Reservar_PedidosConcurrentes_NuncaSobrevendenElMismoStock()
    {
        // 30 pedidos simultáneos de 1 unidad sobre 10 disponibles: exactamente 10 deben aceptarse.
        var tareas = new Task<RespuestaReservaCarga>[30];
        for (int i = 0; i < tareas.Length; i++)
        {
            string pedido = $"SJO-{i:D4}";
            tareas[i] = Task.Run(() => _lim.Participante.ReservarAsync(pedido, "SJO", Lineas(("P001", 1)), null));
        }
        RespuestaReservaCarga[] respuestas = await Task.WhenAll(tareas);

        int aceptadas = 0;
        foreach (RespuestaReservaCarga respuesta in respuestas)
        {
            aceptadas += respuesta.Aceptada ? 1 : 0;
        }
        Assert.Equal(10, aceptadas);
        Assert.Equal(10, _lim.Reservada("P001"));
        Assert.Equal(0, _lim.Disponible("P001"));
        Assert.Equal(10, _lim.Repositorio.ObtenerReservas().Length);
    }

    // ---------------- Fase 2: confirmar ----------------

    [Fact]
    public async Task Confirmar_DescuentaDefinitivamente()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4), ("P002", 2)), null);

        ResultadoOperacionReserva resultado = await _lim.Participante.ConfirmarAsync("SJO-0001", "c-1");

        Assert.Equal(ResultadoOperacionReserva.Aplicada, resultado);
        Assert.Equal(6, _lim.Cantidad("P001"));
        Assert.Equal(0, _lim.Reservada("P001"));
        Assert.Equal(3, _lim.Cantidad("P002"));
        _lim.Repositorio.IntentarObtenerReserva("SJO-0001", out ReservaInventario? reserva);
        Assert.Equal(EstadoReserva.Confirmada, reserva!.Estado);
    }

    [Fact]
    public async Task Confirmar_EsIdempotentePorMensajeYPorEstado()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), null);
        await _lim.Participante.ConfirmarAsync("SJO-0001", "c-1");

        Assert.Equal(ResultadoOperacionReserva.YaAplicada, await _lim.Participante.ConfirmarAsync("SJO-0001", "c-1")); // Mismo IdMensaje.
        Assert.Equal(ResultadoOperacionReserva.YaAplicada, await _lim.Participante.ConfirmarAsync("SJO-0001", "c-2")); // Reintento nuevo.
        Assert.Equal(6, _lim.Cantidad("P001")); // Se descontó una sola vez.
    }

    [Fact]
    public async Task Confirmar_SinReservaOYaLiberada_NoModificaElInventario()
    {
        Assert.Equal(ResultadoOperacionReserva.ReservaInexistente, await _lim.Participante.ConfirmarAsync("SJO-0404", null));

        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), null);
        await _lim.Participante.LiberarAsync("SJO-0001", "SJO", "abortado", null);

        Assert.Equal(ResultadoOperacionReserva.EstadoIncompatible, await _lim.Participante.ConfirmarAsync("SJO-0001", null));
        Assert.Equal(10, _lim.Cantidad("P001"));
        Assert.Equal(0, _lim.Reservada("P001"));
    }

    // ---------------- Fase 2: liberar ----------------

    [Fact]
    public async Task Liberar_DevuelveADisponible()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), null);

        ResultadoOperacionReserva resultado = await _lim.Participante.LiberarAsync("SJO-0001", "SJO", "Otra sede rechazó", "l-1");

        Assert.Equal(ResultadoOperacionReserva.Aplicada, resultado);
        Assert.Equal(10, _lim.Disponible("P001"));
        _lim.Repositorio.IntentarObtenerReserva("SJO-0001", out ReservaInventario? reserva);
        Assert.Equal(EstadoReserva.Liberada, reserva!.Estado);
        Assert.Equal("Otra sede rechazó", reserva.Motivo);
    }

    [Fact]
    public async Task Liberar_DosVeces_NoDevuelveDeMas()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), null);
        await _lim.Participante.ReservarAsync("SJO-0002", "SJO", Lineas(("P001", 3)), null);

        await _lim.Participante.LiberarAsync("SJO-0001", "SJO", null, "l-1");
        Assert.Equal(ResultadoOperacionReserva.YaAplicada, await _lim.Participante.LiberarAsync("SJO-0001", "SJO", null, "l-1"));
        Assert.Equal(ResultadoOperacionReserva.YaAplicada, await _lim.Participante.LiberarAsync("SJO-0001", "SJO", null, "l-2"));

        Assert.Equal(3, _lim.Reservada("P001")); // Sigue la reserva del otro pedido.
    }

    [Fact]
    public async Task Liberar_YaConfirmada_EsIncompatible()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), null);
        await _lim.Participante.ConfirmarAsync("SJO-0001", null);

        Assert.Equal(ResultadoOperacionReserva.EstadoIncompatible, await _lim.Participante.LiberarAsync("SJO-0001", "SJO", null, null));
        Assert.Equal(6, _lim.Cantidad("P001"));
        Assert.Equal(6, _lim.Disponible("P001"));
    }

    [Fact]
    public async Task Liberar_SinReserva_DejaLapidaQueRechazaUnaSolicitudTardia()
    {
        Assert.Equal(ResultadoOperacionReserva.ReservaInexistente, await _lim.Participante.LiberarAsync("SJO-0001", "SJO", "timeout", null));

        RespuestaReservaCarga tardia = await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), null);

        Assert.False(tardia.Aceptada);
        Assert.Contains("liberada", tardia.Motivo);
        Assert.Equal(0, _lim.Reservada("P001"));
        _lim.Repositorio.IntentarObtenerReserva("SJO-0001", out ReservaInventario? lapida);
        Assert.True(lapida!.EsLapida);
    }

    [Fact]
    public async Task IdPedidoVacio_EnConfirmarOLiberar_Lanza()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _lim.Participante.ConfirmarAsync(" ", null));
        await Assert.ThrowsAsync<ArgumentException>(() => _lim.Participante.LiberarAsync("", "SJO", null, null));
    }

    // ---------------- Persistencia y publicación ----------------

    [Fact]
    public async Task Reservas_SobrevivenAUnReinicioYSePuedenConfirmarDespues()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), "m-1");

        SedePrueba reiniciada = _entorno.Reiniciar("LIM");

        Assert.Equal(4, reiniciada.Reservada("P001"));
        Assert.True(reiniciada.Repositorio.FueMensajeProcesado("m-1"));
        Assert.Equal(ResultadoOperacionReserva.Aplicada, await reiniciada.Participante.ConfirmarAsync("SJO-0001", "c-1"));
        Assert.Equal(6, _entorno.Reiniciar("LIM").Cantidad("P001"));
    }

    [Fact]
    public async Task CadaCambioAplicado_DifundeElInventarioDisponible()
    {
        await _lim.Participante.ReservarAsync("SJO-0001", "SJO", Lineas(("P001", 4)), null);
        await _lim.Participante.ConfirmarAsync("SJO-0001", null);
        await _lim.Participante.ReservarAsync("SJO-0002", "SJO", Lineas(("P001", 50)), null); // Rechazada: no difunde.

        MensajeSede[] historial = _entorno.Red.ObtenerHistorial();
        Assert.Equal(2, _entorno.Red.Contar(TipoMensaje.ActualizacionInventario));
        ActualizacionInventarioCarga ultima = historial[historial.Length - 1].ObtenerCarga<ActualizacionInventarioCarga>();
        Assert.True(historial[historial.Length - 1].EsDifusion);
        Assert.Equal(6, ultima.Existencias[0]!.CantidadDisponible);
    }

    [Fact]
    public async Task SinBroker_LaReservaLocalFuncionaIgual()
    {
        _lim.Bus.EstaConectado = false;

        RespuestaReservaCarga respuesta = await _lim.Participante.ReservarAsync("LIM-0001", "LIM", Lineas(("P001", 2)), null);

        Assert.True(respuesta.Aceptada); // La difusión falla, pero se registra y no afecta la reserva.
        Assert.Equal(2, _lim.Reservada("P001"));
    }
}

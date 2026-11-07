using System;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Reservas;
using ConviTEC.Domain.Inventarios;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConviTEC.Tests.Mensajeria;

/// <summary>Protocolo completo entre varias sedes sobre el bus simulado en memoria (sin RabbitMQ).</summary>
public sealed class CoordinadorReservasTests : IDisposable
{
    private readonly EntornoSedes _entorno = new();
    private readonly SedePrueba _sjo;
    private readonly SedePrueba _ala;
    private readonly SedePrueba _lim;

    public CoordinadorReservasTests()
    {
        _sjo = _entorno.Sede("SJO");
        _ala = _entorno.Sede("ALA");
        _lim = _entorno.Sede("LIM");
    }

    public void Dispose() => _entorno.Dispose();

    private static AsignacionReserva Asignar(string sede, params (string Codigo, int Cantidad)[] lineas)
    {
        var resultado = new LineaReserva[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            resultado[i] = new LineaReserva(lineas[i].Codigo, lineas[i].Cantidad);
        }
        return new AsignacionReserva(sede, resultado);
    }

    [Fact]
    public async Task TodasAceptan_ReservaEnCadaSedeYConfirmarDescuenta()
    {
        // Pedido de SJO: 12 de P001 partido entre SJO (8) y ALA (4), más 2 de P003 que solo tiene LIM.
        ResultadoReservaDistribuida resultado = await _sjo.Coordinador.ReservarAsync("SJO-0001", new[]
        {
            Asignar("SJO", ("P001", 8)),
            Asignar("ALA", ("P001", 4)),
            Asignar("LIM", ("P003", 2)),
        });

        Assert.True(resultado.Exitosa);
        Assert.Null(resultado.Motivo);
        Assert.Null(resultado.Liberacion);
        Assert.Equal(3, resultado.ObtenerRespuestas().Length);
        Assert.Equal(8, _sjo.Reservada("P001"));
        Assert.Equal(4, _ala.Reservada("P001"));
        Assert.Equal(2, _lim.Reservada("P003"));
        Assert.Equal(2, _entorno.Red.Contar(TipoMensaje.SolicitudReserva)); // La sede local no se envía mensajes a sí misma.

        ResultadoFaseDos confirmacion = await _sjo.Coordinador.ConfirmarAsync("SJO-0001", new[] { "SJO", "ALA", "LIM" });

        Assert.True(confirmacion.Completo);
        Assert.Equal(2, _sjo.Cantidad("P001"));
        Assert.Equal(6, _ala.Cantidad("P001"));
        Assert.Equal(2, _lim.Cantidad("P003"));
        Assert.Equal(0, _lim.Reservada("P003"));
    }

    [Fact]
    public async Task UnaSedeRechaza_ElPedidoFallaYSeLiberanLasDemas()
    {
        ResultadoReservaDistribuida resultado = await _sjo.Coordinador.ReservarAsync("SJO-0002", new[]
        {
            Asignar("SJO", ("P001", 5)),
            Asignar("ALA", ("P001", 3)),
            Asignar("LIM", ("P002", 99)), // LIM solo tiene 5.
        });

        Assert.False(resultado.Exitosa);
        Assert.Contains("LIM", resultado.Motivo);
        Assert.Equal(EstadoRespuestaSede.Rechazada, Respuesta(resultado, "LIM").Estado);
        Assert.Equal(new[] { "SJO", "ALA" }, resultado.Liberacion!.ObtenerSedesNotificadas());

        Assert.Equal(0, _sjo.Reservada("P001"));
        Assert.Equal(0, _ala.Reservada("P001"));
        Assert.Equal(10, _ala.Disponible("P001"));
        Assert.Equal(0, _entorno.Red.Contar(TipoMensaje.LiberarReserva, "LIM")); // A quien rechazó no se le libera.
    }

    [Fact]
    public async Task SedeQueNoResponde_SeTrataComoRechazoYAlVolverQuedaSinReserva()
    {
        _lim.Bus.DetenerRecepcion(); // LIM "apagada": sus mensajes esperan en su cola.
        var coordinadorConPlazoCorto = new CoordinadorReservas(_sjo.Bus, _sjo.Participante, _sjo.Gestor,
            EntornoSedes.PlazoCorto, NullLogger<CoordinadorReservas>.Instance);

        ResultadoReservaDistribuida resultado = await coordinadorConPlazoCorto.ReservarAsync("SJO-0003", new[]
        {
            Asignar("ALA", ("P001", 2)),
            Asignar("LIM", ("P003", 1)),
        });

        Assert.False(resultado.Exitosa);
        Assert.Equal(EstadoRespuestaSede.SinRespuesta, Respuesta(resultado, "LIM").Estado);
        Assert.Equal(0, _ala.Reservada("P001")); // ALA ya fue liberada.
        // Para LIM quedaron en cola: la solicitud y la liberación (en ese orden), más las 2 difusiones de inventario de ALA.
        Assert.Equal(1, _entorno.Red.Contar(TipoMensaje.SolicitudReserva, "LIM"));
        Assert.Equal(1, _entorno.Red.Contar(TipoMensaje.LiberarReserva, "LIM"));
        Assert.Equal(4, _lim.Bus.MensajesRetenidos);

        // LIM vuelve: procesa la solicitud (reserva) y luego la liberación (devuelve). Resultado neto: nada reservado.
        await _lim.Bus.ReanudarRecepcionAsync();

        Assert.Equal(0, _lim.Reservada("P003"));
        _lim.Repositorio.IntentarObtenerReserva("SJO-0003", out ReservaInventario? reserva);
        Assert.Equal(EstadoReserva.Liberada, reserva!.Estado);
        Assert.Equal(0, _sjo.Gestor.CantidadPendientes); // La respuesta tardía de LIM se descartó sin error.
    }

    [Fact]
    public async Task BrokerCaido_ErrorDeComunicacionYSeLiberaLoLocal()
    {
        _sjo.Bus.EstaConectado = false;

        ResultadoReservaDistribuida resultado = await _sjo.Coordinador.ReservarAsync("SJO-0004", new[]
        {
            Asignar("SJO", ("P001", 1)),
            Asignar("ALA", ("P001", 1)),
        });

        Assert.False(resultado.Exitosa);
        Assert.Equal(EstadoRespuestaSede.ErrorComunicacion, Respuesta(resultado, "ALA").Estado);
        Assert.Equal(0, _sjo.Reservada("P001"));
        Assert.Equal(0, _ala.Reservada("P001"));
        Assert.Equal(0, _sjo.Gestor.CantidadPendientes);
    }

    [Fact]
    public async Task ConfirmarConBrokerCaido_InformaLasSedesParaReintentar()
    {
        await _sjo.Coordinador.ReservarAsync("SJO-0005", new[] { Asignar("SJO", ("P001", 1)), Asignar("ALA", ("P001", 1)) });
        _sjo.Bus.EstaConectado = false;

        ResultadoFaseDos confirmacion = await _sjo.Coordinador.ConfirmarAsync("SJO-0005", new[] { "SJO", "ALA" });

        Assert.False(confirmacion.Completo);
        Assert.Equal(new[] { "SJO" }, confirmacion.ObtenerSedesNotificadas());
        Assert.Equal(new[] { "ALA" }, confirmacion.ObtenerSedesConError());
        Assert.Equal(1, _ala.Reservada("P001")); // ALA conserva su reserva hasta que llegue la confirmación.

        _sjo.Bus.EstaConectado = true;
        Assert.True((await _sjo.Coordinador.ConfirmarAsync("SJO-0005", confirmacion.ObtenerSedesConError())).Completo);
        Assert.Equal(9, _ala.Cantidad("P001"));
    }

    [Fact]
    public async Task EntregasDuplicadas_NoDuplicanEfectos()
    {
        _entorno.Red.DuplicarEntregas = true;

        ResultadoReservaDistribuida resultado = await _sjo.Coordinador.ReservarAsync("SJO-0006", new[]
        {
            Asignar("ALA", ("P001", 3)),
            Asignar("LIM", ("P001", 2)),
        });
        await _sjo.Coordinador.ConfirmarAsync("SJO-0006", new[] { "ALA", "LIM" });

        Assert.True(resultado.Exitosa);
        Assert.Equal(7, _ala.Cantidad("P001"));
        Assert.Equal(8, _lim.Cantidad("P001"));
        Assert.Equal(0, _ala.Reservada("P001"));
    }

    [Fact]
    public async Task DosCoordinadoresCompitenPorElMismoStock_SoloUnoLoObtiene()
    {
        // SJO y ALA piden a la vez 4 de los 4 P003 de LIM.
        Task<ResultadoReservaDistribuida> desdeSjo = Task.Run(() =>
            _sjo.Coordinador.ReservarAsync("SJO-0007", new[] { Asignar("LIM", ("P003", 4)) }));
        Task<ResultadoReservaDistribuida> desdeAla = Task.Run(() =>
            _ala.Coordinador.ReservarAsync("ALA-0007", new[] { Asignar("LIM", ("P003", 4)) }));
        ResultadoReservaDistribuida[] resultados = await Task.WhenAll(desdeSjo, desdeAla);

        Assert.True(resultados[0].Exitosa ^ resultados[1].Exitosa);
        Assert.Equal(4, _lim.Reservada("P003"));
        Assert.Equal(0, _lim.Disponible("P003"));
    }

    [Fact]
    public async Task TrasLaReserva_LasDemasSedesVenElInventarioActualizado()
    {
        await _sjo.Coordinador.ReservarAsync("SJO-0008", new[] { Asignar("LIM", ("P003", 3)) });

        Assert.True(_sjo.Repositorio.IntentarObtenerInventarioRemoto("LIM", out InventarioRemoto? copiaEnSjo));
        Assert.Equal(1, copiaEnSjo.DisponibleDe("P003"));
        Assert.True(_ala.Repositorio.IntentarObtenerInventarioRemoto("LIM", out InventarioRemoto? copiaEnAla));
        Assert.Equal(1, copiaEnAla.DisponibleDe("P003"));
        Assert.False(_lim.Repositorio.IntentarObtenerInventarioRemoto("LIM", out _)); // Nunca se copia a sí misma.
        Assert.Equal(4, _lim.Cantidad("P003")); // Solo LIM modificó su inventario real.
    }

    [Fact]
    public async Task Validaciones_DeEntrada()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _sjo.Coordinador.ReservarAsync(" ", new[] { Asignar("ALA", ("P001", 1)) }));
        await Assert.ThrowsAsync<ArgumentException>(() => _sjo.Coordinador.ReservarAsync("SJO-1", Array.Empty<AsignacionReserva>()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => _sjo.Coordinador.ReservarAsync("SJO-1", null!));
        await Assert.ThrowsAsync<ArgumentException>(() => _sjo.Coordinador.ReservarAsync("SJO-1",
            new[] { Asignar("ALA", ("P001", 1)), Asignar("ala", ("P002", 1)) }));
        Assert.Throws<ArgumentException>(() => new AsignacionReserva("ALA", Array.Empty<LineaReserva>()));
        Assert.Throws<ArgumentException>(() => new AsignacionReserva("ALA",
            new[] { new LineaReserva("P001", 1), new LineaReserva("P001", 2) }));
    }

    private static RespuestaSedeReserva Respuesta(ResultadoReservaDistribuida resultado, string sede)
    {
        foreach (RespuestaSedeReserva respuesta in resultado.ObtenerRespuestas())
        {
            if (respuesta.CodigoSede == sede)
            {
                return respuesta;
            }
        }
        throw new InvalidOperationException($"No hay respuesta de {sede}.");
    }
}

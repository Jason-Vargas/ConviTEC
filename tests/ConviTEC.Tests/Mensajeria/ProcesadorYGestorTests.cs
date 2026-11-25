using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Domain.Inventarios;

namespace ConviTEC.Tests.Mensajeria;

public sealed class ProcesadorMensajesSedeTests : IDisposable
{
    private readonly EntornoSedes _entorno = new();
    private readonly SedePrueba _sjo;

    public ProcesadorMensajesSedeTests()
    {
        _sjo = _entorno.Sede("SJO");
    }

    public void Dispose() => _entorno.Dispose();

    private static ActualizacionInventarioCarga Inventario(params (string Codigo, int Disponible)[] existencias)
    {
        var resultado = new ExistenciaPublicadaCarga?[existencias.Length];
        for (int i = 0; i < existencias.Length; i++)
        {
            resultado[i] = new ExistenciaPublicadaCarga
            {
                CodigoProducto = existencias[i].Codigo, Nombre = "Producto", Categoria = "Varios", Precio = 100,
                CantidadDisponible = existencias[i].Disponible,
            };
        }
        return new ActualizacionInventarioCarga { Existencias = resultado };
    }

    private static MensajeSede Mensaje(string origen, string? destino, CargaMensaje carga, DateTime? marca = null, string? id = null) =>
        new(carga.ObtenerTipo(), id ?? Guid.NewGuid().ToString("N"), null, origen, destino, marca ?? DateTime.UtcNow, carga);

    [Fact]
    public async Task ActualizacionDeOtraSede_ReemplazaSuCopia()
    {
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", null, Inventario(("P001", 7), ("P003", 2))), CancellationToken.None);

        Assert.True(_sjo.Repositorio.IntentarObtenerInventarioRemoto("LIM", out InventarioRemoto? copia));
        Assert.Equal(7, copia.DisponibleDe("P001"));
        Assert.Equal(2, copia.DisponibleDe("P003"));
    }

    [Fact]
    public async Task ActualizacionMasViejaQueLaGuardada_SeIgnora()
    {
        DateTime ahora = DateTime.UtcNow;
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", null, Inventario(("P001", 7)), ahora), CancellationToken.None);
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", null, Inventario(("P001", 99)), ahora.AddSeconds(-30)), CancellationToken.None);

        _sjo.Repositorio.IntentarObtenerInventarioRemoto("LIM", out InventarioRemoto? copia);
        Assert.Equal(7, copia!.DisponibleDe("P001"));
    }

    [Fact]
    public async Task ActualizacionConExistenciasInvalidas_ConservaLasValidas()
    {
        ActualizacionInventarioCarga carga = Inventario(("P001", 7), ("P002", -1), ("", 3), ("P001", 1));
        carga.Existencias = new[] { carga.Existencias[0], carga.Existencias[1], carga.Existencias[2], carga.Existencias[3], null };

        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", null, carga), CancellationToken.None);

        _sjo.Repositorio.IntentarObtenerInventarioRemoto("LIM", out InventarioRemoto? copia);
        Assert.Equal(1, copia!.CantidadProductos);
        Assert.Equal(7, copia.DisponibleDe("P001"));
    }

    [Fact]
    public async Task DifusionPropiaYMensajesParaOtraSede_SeIgnoran()
    {
        await _sjo.Procesador.ProcesarAsync(Mensaje("SJO", null, Inventario(("P001", 1))), CancellationToken.None);
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", "ALA", new ConfirmarReservaCarga { IdPedido = "LIM-1" }), CancellationToken.None);

        Assert.Empty(_sjo.Repositorio.ObtenerInventariosRemotos());
        Assert.Empty(_sjo.Repositorio.ObtenerReservas());
    }

    [Fact]
    public async Task SolicitudSincronizacion_RespondeSoloAQuienLaPidio()
    {
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", null, new SolicitudSincronizacionCarga()), CancellationToken.None);

        // Responde con su inventario y con sus estadísticas, ambos solo a quien pidió la sincronización.
        MensajeSede[] historial = _entorno.Red.ObtenerHistorial();
        Assert.Equal(2, historial.Length);
        MensajeSede respuesta = historial[0];
        Assert.Equal(TipoMensaje.ActualizacionInventario, respuesta.Tipo);
        Assert.Equal("LIM", respuesta.SedeDestino);
        Assert.Equal(2, respuesta.ObtenerCarga<ActualizacionInventarioCarga>().Existencias.Length);
        Assert.Equal(TipoMensaje.ActualizacionEstadisticas, historial[1].Tipo);
        Assert.Equal("SJO", historial[1].SedeOrigen);
        Assert.Equal("LIM", historial[1].SedeDestino);
    }

    [Fact]
    public async Task SincronizarAlArrancar_TodasLasSedesQuedanConLaCopiaDeLasDemas()
    {
        SedePrueba ala = _entorno.Sede("ALA");
        SedePrueba lim = _entorno.Sede("LIM");

        await lim.Procesador.SincronizarAsync();

        Assert.Equal(2, lim.Repositorio.ObtenerInventariosRemotos().Length); // SJO y ALA le respondieron.
        Assert.True(_sjo.Repositorio.IntentarObtenerInventarioRemoto("LIM", out InventarioRemoto? copia)); // Su difusión.
        Assert.Equal(4, copia.DisponibleDe("P003"));
        Assert.True(ala.Repositorio.IntentarObtenerInventarioRemoto("LIM", out _));
    }

    [Fact]
    public async Task SolicitudReservaRemota_SeRespondeConLaMismaCorrelacion()
    {
        var solicitud = new MensajeSede(TipoMensaje.SolicitudReserva, "sol-1", null, "LIM", "SJO", DateTime.UtcNow,
            new SolicitudReservaCarga { IdPedido = "LIM-0001", Lineas = new LineaSolicitadaCarga?[] { new() { CodigoProducto = "P001", Cantidad = 2 } } });

        await _sjo.Procesador.ProcesarAsync(solicitud, CancellationToken.None);

        MensajeSede? respuesta = null;
        foreach (MensajeSede mensaje in _entorno.Red.ObtenerHistorial())
        {
            if (mensaje.Tipo == TipoMensaje.RespuestaReserva)
            {
                respuesta = mensaje;
            }
        }
        Assert.NotNull(respuesta);
        Assert.Equal("sol-1", respuesta.IdCorrelacion);
        Assert.Equal("LIM", respuesta.SedeDestino);
        Assert.True(respuesta.ObtenerCarga<RespuestaReservaCarga>().Aceptada);
        Assert.Equal(2, _sjo.Reservada("P001"));
    }

    [Fact]
    public async Task MensajesConDatosInvalidos_SeDescartanSinExcepcion()
    {
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", "SJO", new ConfirmarReservaCarga { IdPedido = null }), CancellationToken.None);
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", "SJO", new LiberarReservaCarga { IdPedido = "  " }), CancellationToken.None);
        await _sjo.Procesador.ProcesarAsync(Mensaje("LIM", "SJO", new SolicitudReservaCarga { IdPedido = "LIM-1", Lineas = null! }),
            CancellationToken.None);

        Assert.Empty(_sjo.Repositorio.ObtenerReservas());
        Assert.Equal(0, _sjo.Reservada("P001"));
    }

    [Fact]
    public async Task ConfirmarRepetidoConElMismoIdMensaje_SeAplicaUnaVez()
    {
        await _sjo.Participante.ReservarAsync("LIM-0001", "LIM", new LineaSolicitadaCarga?[] { new() { CodigoProducto = "P001", Cantidad = 3 } }, null);
        MensajeSede confirmar = Mensaje("LIM", "SJO", new ConfirmarReservaCarga { IdPedido = "LIM-0001" }, id: "conf-1");

        await _sjo.Procesador.ProcesarAsync(confirmar, CancellationToken.None);
        await _sjo.Procesador.ProcesarAsync(confirmar, CancellationToken.None);

        Assert.Equal(7, _sjo.Cantidad("P001"));
    }
}

public class GestorRespuestasPendientesTests
{
    private static MensajeSede Respuesta(string idCorrelacion) =>
        new(TipoMensaje.RespuestaReserva, Guid.NewGuid().ToString("N"), idCorrelacion, "LIM", "SJO", DateTime.UtcNow,
            new RespuestaReservaCarga { IdPedido = "SJO-1", Aceptada = true });

    [Fact]
    public async Task RespuestaATiempo_CompletaLaEspera()
    {
        var gestor = new GestorRespuestasPendientes();
        Task<MensajeSede?> espera = gestor.Registrar("sol-1", TimeSpan.FromSeconds(5));

        Assert.Equal(1, gestor.CantidadPendientes);
        Assert.True(gestor.EntregarRespuesta(Respuesta("sol-1")));

        MensajeSede? respuesta = await espera;
        Assert.Equal("sol-1", respuesta!.IdCorrelacion);
        Assert.Equal(0, gestor.CantidadPendientes);
    }

    [Fact]
    public async Task SinRespuesta_VenceElPlazoYDevuelveNull()
    {
        var gestor = new GestorRespuestasPendientes();

        MensajeSede? respuesta = await gestor.Registrar("sol-1", TimeSpan.FromMilliseconds(50));

        Assert.Null(respuesta);
        Assert.Equal(0, gestor.CantidadPendientes);
        Assert.False(gestor.EntregarRespuesta(Respuesta("sol-1"))); // Llegó tarde.
    }

    [Fact]
    public async Task CorrelacionDesconocidaDescartarYCancelar()
    {
        var gestor = new GestorRespuestasPendientes();
        Assert.False(gestor.EntregarRespuesta(Respuesta("nadie-espera")));

        Task<MensajeSede?> descartada = gestor.Registrar("sol-1", TimeSpan.FromSeconds(5));
        Assert.True(gestor.Descartar("sol-1"));
        Assert.Null(await descartada);
        Assert.False(gestor.Descartar("sol-1"));

        using var cancelacion = new CancellationTokenSource();
        Task<MensajeSede?> cancelada = gestor.Registrar("sol-2", TimeSpan.FromSeconds(5), cancelacion.Token);
        cancelacion.Cancel();
        Assert.Null(await cancelada);
    }

    [Fact]
    public void RegistroInvalidoODuplicado_Lanza()
    {
        var gestor = new GestorRespuestasPendientes();
        gestor.Registrar("sol-1", TimeSpan.FromSeconds(5));

        // Registrar valida de forma síncrona (lanza antes de devolver la tarea).
        void Registrar(string id, TimeSpan plazo) => _ = gestor.Registrar(id, plazo);
        Assert.Throws<ArgumentException>(() => Registrar("sol-1", TimeSpan.FromSeconds(5)));
        Assert.Throws<ArgumentException>(() => Registrar(" ", TimeSpan.FromSeconds(5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Registrar("sol-2", TimeSpan.Zero));
    }
}

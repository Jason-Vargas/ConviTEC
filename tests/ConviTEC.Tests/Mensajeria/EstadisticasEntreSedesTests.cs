using System;
using System.Threading.Tasks;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Pedidos;

namespace ConviTEC.Tests.Mensajeria;

/// <summary>
/// Estadísticas globales entre sedes reales de prueba (repositorios JSON propios + bus en memoria): cada sede solo conoce
/// las ventas de las demás por los mensajes ActualizacionEstadisticas, nunca leyendo sus archivos.
/// </summary>
public sealed class EstadisticasEntreSedesTests : IDisposable
{
    private readonly EntornoSedes _entorno = new();

    public void Dispose() => _entorno.Dispose();

    /// <summary>Registra un pedido de un producto, entrega todo y difunde las estadísticas (lo que hace la API tras entregar).</summary>
    private static async Task VenderYEntregarAsync(SedePrueba sede, string destino, string producto, int cantidad)
    {
        ResultadoRegistroPedido registro = await sede.Pedidos.RegistrarPedidoAsync(new[] { new LineaSolicitud(producto, cantidad) }, destino);
        Assert.True(registro.Aceptado);
        sede.Entregas.EjecutarRecorridoCompleto(DateTime.Now.AddMinutes(1));
        await sede.Sincronizador.PublicarAsync(null);
    }

    private static string[] Codigos(IngresoProductoGlobal[] productos)
    {
        var codigos = new string[productos.Length];
        for (int i = 0; i < productos.Length; i++)
        {
            codigos[i] = productos[i].CodigoProducto;
        }
        return codigos;
    }

    [Fact]
    public async Task DosSedesEntregan_CadaUnaVeElRankingGlobalCombinado()
    {
        SedePrueba sjo = _entorno.Sede("SJO");
        SedePrueba lim = _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync();

        await VenderYEntregarAsync(sjo, "Heredia", "P001", 2);    // SJO: ₡2 700 en 20 min  = 135 ₡/min
        await VenderYEntregarAsync(lim, "Cartago", "P002", 1);    // LIM: ₡3 200 en 135 min ≈ 23,70 ₡/min

        foreach (SedePrueba sede in new[] { sjo, lim })
        {
            ResultadoIngresosGlobales ingresos = sede.Globales.ObtenerIngresosPorProducto();
            Assert.Equal(5900m, ingresos.IngresosTotales);
            Assert.Equal(new[] { "P002", "P001" }, Codigos(ingresos.ObtenerProductos()));   // Café 3 200 > Arroz 2 700.

            ResultadoProductoEstrellaGlobal estrella = sede.Globales.ObtenerProductoEstrella();
            IngresoProductoGlobal ganador = Assert.Single(estrella.ObtenerProductos());
            Assert.Equal("P002", ganador.CodigoProducto);
            Assert.Equal("LIM", Assert.Single(ganador.ObtenerAportes()).CodigoSede);

            RendimientoPedidoGlobal[] peores = sede.Globales.ObtenerPeoresPedidos(5).ObtenerPeores();
            Assert.Equal(new[] { "LIM-0001", "SJO-0001" }, new[] { peores[0].IdPedido, peores[1].IdPedido });
            Assert.Equal(new[] { "LIM", "SJO" }, new[] { peores[0].CodigoSede, peores[1].CodigoSede });
        }

        // El resumen LOCAL no cambia: cada sede sigue viendo solo lo suyo en las métricas por sede.
        Assert.Equal(2700m, sjo.Estadisticas.ObtenerIngresosTotales());
        Assert.Equal(3200m, lim.Estadisticas.ObtenerIngresosTotales());
    }

    [Fact]
    public async Task Cobertura_MarcaSinDatosALaSedeApagada()
    {
        SedePrueba sjo = _entorno.Sede("SJO");
        _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync();   // LIB y ALA nunca se crearon: están "apagadas".

        CoberturaSede[] cobertura = sjo.Globales.ObtenerCobertura();

        Assert.Equal(new[] { false, false, true, true }, new[] { cobertura[0].TieneDatos, cobertura[1].TieneDatos, cobertura[2].TieneDatos, cobertura[3].TieneDatos });
        Assert.Equal(new[] { "ALA", "LIB", "LIM", "SJO" }, new[] { cobertura[0].CodigoSede, cobertura[1].CodigoSede, cobertura[2].CodigoSede, cobertura[3].CodigoSede });
        Assert.NotNull(cobertura[2].FechaActualizacion);
    }

    [Fact]
    public async Task SedeQueArrancaDespues_RecibeLasEstadisticasAlSincronizar()
    {
        SedePrueba sjo = _entorno.Sede("SJO");
        await VenderYEntregarAsync(sjo, "Heredia", "P001", 2);    // Nadie más escuchaba cuando SJO publicó.

        SedePrueba ala = _entorno.Sede("ALA");
        Assert.False(ala.Globales.ObtenerIngresosPorProducto().HayVentas);
        await ala.Procesador.SincronizarAsync();                   // ALA pide la sincronización y SJO le responde también con estadísticas.

        Assert.Equal(2700m, ala.Globales.ObtenerIngresosPorProducto().IngresosTotales);
        CoberturaSede sjoEnCobertura = ala.Globales.ObtenerCobertura()[3];   // Orden por código: ALA, LIB, LIM, SJO.
        Assert.Equal("SJO", sjoEnCobertura.CodigoSede);
        Assert.True(sjoEnCobertura.TieneDatos);
    }

    [Fact]
    public async Task ReiniciarUnaSede_ConservaLasCopiasRemotasEnDisco()
    {
        SedePrueba sjo = _entorno.Sede("SJO");
        SedePrueba lim = _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync();
        await VenderYEntregarAsync(lim, "Cartago", "P002", 1);
        Assert.Equal(3200m, sjo.Globales.ObtenerIngresosPorProducto().IngresosTotales);

        SedePrueba reiniciada = _entorno.Reiniciar("SJO");   // Sin bus conectado al resto: solo puede usar su archivo.

        Assert.Equal(3200m, reiniciada.Globales.ObtenerIngresosPorProducto().IngresosTotales);
        Assert.True(reiniciada.RepositorioEstadisticas.IntentarObtenerEstadisticasRemotas("LIM", out _));
    }

    [Fact]
    public async Task EstadisticasPropiasNoSeGuardanComoRemotas()
    {
        SedePrueba sjo = _entorno.Sede("SJO");
        SedePrueba lim = _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync();
        await VenderYEntregarAsync(sjo, "Heredia", "P001", 1);

        Assert.False(sjo.RepositorioEstadisticas.IntentarObtenerEstadisticasRemotas("SJO", out _));
        Assert.True(lim.RepositorioEstadisticas.IntentarObtenerEstadisticasRemotas("SJO", out _));
        Assert.Equal(1350m, sjo.Globales.ObtenerIngresosPorProducto().IngresosTotales);   // No se cuenta doble.
    }
}

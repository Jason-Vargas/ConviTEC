using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using ConviTEC.Tests.Mensajeria;
using ConviTEC.Web.Api.Dtos;

namespace ConviTEC.Tests.Web;

/// <summary>
/// Dos instancias de la aplicación web (SJO y LIM), cada una con sus propios archivos, comunicadas SOLO por el bus
/// en memoria (en producción, RabbitMQ). Verifica por HTTP la sincronización del catálogo global y un pedido que
/// necesita stock de la otra sede.
/// </summary>
public sealed class ApiVariasSedesTests : IAsyncLifetime
{
    private readonly string _raiz = FabricaSedePrueba.CrearRaizDatos();
    private readonly RedEnMemoria _red = new();
    private FabricaSedePrueba _sanJose = null!;
    private FabricaSedePrueba _limon = null!;
    private HttpClient _clienteSanJose = null!;
    private HttpClient _clienteLimon = null!;

    public async Task InitializeAsync()
    {
        _sanJose = new FabricaSedePrueba("SJO", _raiz, _red);
        _limon = new FabricaSedePrueba("LIM", _raiz, _red);
        _clienteSanJose = _sanJose.CreateClient();
        _clienteLimon = _limon.CreateClient();
        await _sanJose.ConectarMensajeriaAsync();
        await _limon.ConectarMensajeriaAsync();
    }

    public Task DisposeAsync()
    {
        _clienteSanJose.Dispose();
        _clienteLimon.Dispose();
        _sanJose.Dispose();
        _limon.Dispose();
        FabricaSedePrueba.BorrarRaizDatos(_raiz);
        return Task.CompletedTask;
    }

    private static async Task<int> DisponibleEn(HttpClient cliente, string producto, string sede)
    {
        CatalogoGlobalDto catalogo = await (await cliente.GetAsync("/api/catalogo/global")).LeerAsync<CatalogoGlobalDto>();
        ProductoGlobalDto fila = ClienteApi.Buscar(catalogo.Productos, p => p.Codigo == producto);
        return ClienteApi.Buscar(fila.PorSede, d => d.CodigoSede == sede).Disponible;
    }

    [Fact]
    public async Task CatalogoGlobal_MuestraElInventarioDeLaOtraSede()
    {
        CatalogoGlobalDto catalogo = await (await _clienteSanJose.GetAsync("/api/catalogo/global")).LeerAsync<CatalogoGlobalDto>();

        Assert.Contains(catalogo.Productos, p => ClienteApi.Existe(p.PorSede, d => d.CodigoSede == "LIM" && d.TieneDatos && d.Disponible > 0));
        InfoSedeDto sede = await (await _clienteSanJose.GetAsync("/api/sede")).LeerAsync<InfoSedeDto>();
        Assert.True(ClienteApi.Buscar(sede.Sedes, s => s.Codigo == "LIM").TieneDatos);
    }

    [Fact]
    public async Task PedidoQueNecesitaStockDeLimon_ReservaEnAmbasYSeSincroniza()
    {
        int localSjo = await DisponibleEn(_clienteSanJose, "P001", "SJO");
        int enLimon = await DisponibleEn(_clienteLimon, "P001", "LIM");

        HttpResponseMessage respuesta = await _clienteSanJose.EnviarAsync("/api/pedidos",
            new { destino = "Limón", lineas = new[] { new { codigoProducto = "P001", cantidad = localSjo + 2 } } });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        ResultadoPedidoDto resultado = await respuesta.LeerAsync<ResultadoPedidoDto>();
        Assert.Equal(new[] { "SJO", "LIM" }, resultado.Pedido!.SedesParticipantes);

        // Limón descontó sus 2 unidades y San José ve la nueva cifra por la difusión del inventario.
        Assert.Equal(enLimon - 2, await DisponibleEn(_clienteLimon, "P001", "LIM"));
        Assert.Equal(enLimon - 2, await DisponibleEn(_clienteSanJose, "P001", "LIM"));
        Assert.Equal(0, await DisponibleEn(_clienteSanJose, "P001", "SJO"));
    }

    private static async Task VenderYEntregarAsync(HttpClient cliente, string destino, string producto, int cantidad)
    {
        HttpResponseMessage pedido = await cliente.EnviarAsync("/api/pedidos",
            new { destino, lineas = new[] { new { codigoProducto = producto, cantidad } } });
        Assert.Equal(HttpStatusCode.Created, pedido.StatusCode);
        ResultadoEntregasDto entrega = await (await cliente.PostAsync("/api/entregas/recorrido-completo", null)).LeerAsync<ResultadoEntregasDto>();
        Assert.True(entrega.HuboEntregas);
    }

    [Fact]
    public async Task EstadisticasGlobales_DosSedesEntregan_CadaUnaVeElRankingCombinado()
    {
        await VenderYEntregarAsync(_clienteSanJose, "Heredia", "P001", 2);   // SJO: ₡2 700 en 20 min  = 135 ₡/min
        await VenderYEntregarAsync(_clienteLimon, "Cartago", "P005", 1);     // LIM: ₡4 100 en 135 min ≈ 30,37 ₡/min

        foreach (HttpClient cliente in new[] { _clienteSanJose, _clienteLimon })
        {
            IngresosGlobalesDto ingresos = await (await cliente.GetAsync("/api/estadisticas/global/ingresos-por-producto")).LeerAsync<IngresosGlobalesDto>();
            Assert.Equal(6800m, ingresos.IngresosTotales);
            Assert.Equal(new[] { "P005", "P001" }, ClienteApi.Mapear(ingresos.Productos, p => p.Codigo));
            Assert.Equal("LIM", Assert.Single(ingresos.Productos[0].PorSede).CodigoSede);

            ProductoEstrellaGlobalDto estrella = await (await cliente.GetAsync("/api/estadisticas/global/producto-estrella")).LeerAsync<ProductoEstrellaGlobalDto>();
            Assert.True(estrella.HayVentas);
            Assert.False(estrella.HayEmpate);
            Assert.Equal("P005", Assert.Single(estrella.Productos).Codigo);

            PeoresPedidosGlobalesDto peores = await (await cliente.GetAsync("/api/estadisticas/global/peores-pedidos?n=5")).LeerAsync<PeoresPedidosGlobalesDto>();
            Assert.Equal(new[] { "LIM", "SJO" }, ClienteApi.Mapear(peores.Peores, r => r.Sede));
            Assert.Equal(2, peores.TotalEvaluados);

            // Cobertura: SJO y LIM tienen datos; ALA y LIB nunca arrancaron en este entorno.
            Assert.Equal("Sin datos de: ALA, LIB", ingresos.NotaCobertura);
            Assert.Equal(ingresos.NotaCobertura, estrella.NotaCobertura);
            Assert.Equal(ingresos.NotaCobertura, peores.NotaCobertura);
            Assert.False(ClienteApi.Buscar(ingresos.Cobertura, s => s.Codigo == "LIB").TieneDatos);
            Assert.True(ClienteApi.Buscar(ingresos.Cobertura, s => s.Codigo == "SJO").TieneDatos);
        }

        // Las métricas por sede siguen mostrando solo lo propio.
        HistorialVentasDto ventasSanJose = await (await _clienteSanJose.GetAsync("/api/ventas")).LeerAsync<HistorialVentasDto>();
        Assert.Equal(2700m, ventasSanJose.IngresosTotales);
    }

    [Fact]
    public async Task EstadisticasGlobales_SinVentasYParametroInvalido()
    {
        ProductoEstrellaGlobalDto estrella = await (await _clienteSanJose.GetAsync("/api/estadisticas/global/producto-estrella")).LeerAsync<ProductoEstrellaGlobalDto>();
        Assert.False(estrella.HayVentas);
        Assert.Empty(estrella.Productos);
        PeoresPedidosGlobalesDto peores = await (await _clienteSanJose.GetAsync("/api/estadisticas/global/peores-pedidos")).LeerAsync<PeoresPedidosGlobalesDto>();
        Assert.Equal(5, peores.Solicitados);
        Assert.Empty(peores.Peores);

        Assert.Equal(HttpStatusCode.BadRequest, (await _clienteSanJose.GetAsync("/api/estadisticas/global/peores-pedidos?n=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _clienteSanJose.GetAsync("/api/estadisticas/global/peores-pedidos?n=abc")).StatusCode);
    }
}

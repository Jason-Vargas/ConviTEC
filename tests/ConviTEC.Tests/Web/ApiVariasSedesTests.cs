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
}

using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Tests.Mensajeria;
using ConviTEC.Web.Api.Dtos;

namespace ConviTEC.Tests.Web;

/// <summary>
/// Pruebas de la API HTTP de una sede (aplicación real en memoria, sin RabbitMQ): rutas, DTOs, códigos HTTP y
/// mensajes de error. Cada prueba usa su propia carpeta de datos, creada desde la semilla del repositorio.
/// </summary>
public sealed class ApiSedeTests : IDisposable
{
    private readonly string _raiz = FabricaSedePrueba.CrearRaizDatos();
    private readonly FabricaSedePrueba _fabrica;
    private readonly HttpClient _cliente;

    public ApiSedeTests()
    {
        _fabrica = new FabricaSedePrueba("SJO", _raiz, new RedEnMemoria());
        _cliente = _fabrica.CreateClient();
    }

    public void Dispose()
    {
        _cliente.Dispose();
        _fabrica.Dispose();
        FabricaSedePrueba.BorrarRaizDatos(_raiz);
    }

    private async Task<T> Obtener<T>(string ruta)
    {
        HttpResponseMessage respuesta = await _cliente.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await respuesta.LeerAsync<T>();
    }

    private async Task<ErrorDto> EsperarError(HttpResponseMessage respuesta, HttpStatusCode codigo)
    {
        Assert.Equal(codigo, respuesta.StatusCode);
        ErrorDto error = await respuesta.LeerAsync<ErrorDto>();
        Assert.Equal((int)codigo, error.Estado);
        Assert.False(string.IsNullOrWhiteSpace(error.Error));
        return error;
    }

    private async Task<PedidoDto> RegistrarAceptado(string destino, string producto = "P001", int cantidad = 1)
    {
        HttpResponseMessage respuesta = await _cliente.EnviarAsync("/api/pedidos",
            new { destino, lineas = new[] { new { codigoProducto = producto, cantidad } } });
        ResultadoPedidoDto resultado = await respuesta.LeerAsync<ResultadoPedidoDto>();
        Assert.True(resultado.Aceptado, resultado.Mensaje);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return resultado.Pedido!;
    }

    // ------------------------------------------------------------------ sede, red, frontend

    [Fact]
    public async Task Sede_InformaLaInstanciaYTodasLasSedesDeLaRed()
    {
        InfoSedeDto sede = await Obtener<InfoSedeDto>("/api/sede");

        Assert.Equal("SJO", sede.Codigo);
        Assert.Equal("San José", sede.Nombre);
        Assert.Equal(4, sede.Sedes.Length);
        EstadoSedeDto local = ClienteApi.Buscar(sede.Sedes, s => s.EsLocal);
        Assert.True(local.TieneDatos);
        Assert.False(ClienteApi.Buscar(sede.Sedes, s => s.Codigo == "LIB").Alcanzable);
        Assert.Empty(sede.AdvertenciasCarga);
    }

    [Fact]
    public async Task Grafo_NodosYAristasParaDibujar()
    {
        GrafoDto grafo = await Obtener<GrafoDto>("/api/grafo");

        Assert.Equal("SJO", grafo.SedeLocal);
        Assert.Equal(13, grafo.Nodos.Length);
        Assert.Equal(15, grafo.Aristas.Length);
        Assert.False(ClienteApi.Buscar(grafo.Nodos, n => n.Nombre == "Cañas").Alcanzable);
        NodoDto sanJose = ClienteApi.Buscar(grafo.Nodos, n => n.Nombre == "San José");
        Assert.True(sanJose.EsSedeLocal);
        Assert.Equal("SJO", sanJose.CodigoSede);
    }

    [Fact]
    public async Task Frontend_SeSirveEnLaRaiz()
    {
        HttpResponseMessage respuesta = await _cliente.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("ConviTEC", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RutaInexistente_404EnJson()
    {
        ErrorDto error = await EsperarError(await _cliente.GetAsync("/api/no-existe"), HttpStatusCode.NotFound);
        Assert.Contains("/api/no-existe", error.Error);
    }

    [Fact]
    public async Task MetodoEquivocado_405ConLosPermitidos()
    {
        HttpResponseMessage respuesta = await _cliente.DeleteAsync("/api/pedidos");

        ErrorDto error = await EsperarError(respuesta, HttpStatusCode.MethodNotAllowed);
        Assert.Contains("GET", error.Error);
        Assert.Contains("POST", error.Error);
    }

    [Fact]
    public async Task CuerpoQueNoEsJson_415()
    {
        HttpResponseMessage respuesta = await _cliente.PostAsync("/api/pedidos", new StringContent("destino=Heredia"));

        ErrorDto error = await EsperarError(respuesta, HttpStatusCode.UnsupportedMediaType);
        Assert.Contains("JSON", error.Error);
    }

    // ------------------------------------------------------------------ inventario y catálogo

    [Fact]
    public async Task InventarioLocal_OrdenadoPorCodigo()
    {
        ItemInventarioDto[] items = await Obtener<ItemInventarioDto[]>("/api/inventario/local");

        Assert.NotEmpty(items);
        for (int i = 1; i < items.Length; i++)
        {
            Assert.True(string.CompareOrdinal(items[i - 1].Codigo, items[i].Codigo) < 0);
        }
        Assert.All(items, i => Assert.Equal(i.Cantidad - i.Reservada, i.Disponible));
    }

    [Fact]
    public async Task CatalogoGlobal_UnaColumnaPorSedeEnElMismoOrden()
    {
        CatalogoGlobalDto catalogo = await Obtener<CatalogoGlobalDto>("/api/catalogo/global");

        Assert.Equal(new[] { "ALA", "LIB", "LIM", "SJO" }, ClienteApi.Mapear(catalogo.Sedes, s => s.Codigo));
        Assert.All(catalogo.Productos, p =>
        {
            Assert.Equal(4, p.PorSede.Length);
            Assert.Equal("SJO", p.PorSede[3].CodigoSede);
            Assert.True(p.PorSede[3].EsLocal);
            Assert.False(p.PorSede[0].TieneDatos); // Sin RabbitMQ no hay datos de Alajuela.
        });
    }

    [Fact]
    public async Task Agregar_ProductoExistente_SumaUnidades()
    {
        ItemInventarioDto antes = ClienteApi.Buscar(await Obtener<ItemInventarioDto[]>("/api/inventario/local"), i => i.Codigo == "P001");

        HttpResponseMessage respuesta = await _cliente.EnviarAsync("/api/inventario/agregar", new { codigoProducto = "p001", unidades = 7 });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        ResultadoAgregarDto resultado = await respuesta.LeerAsync<ResultadoAgregarDto>();
        Assert.False(resultado.ProductoNuevo);
        Assert.Equal(antes.Cantidad + 7, resultado.Item.Cantidad);
    }

    [Fact]
    public async Task Agregar_ProductoDesconocidoSinDatos_400ConLoQueFalta()
    {
        ErrorDto error = await EsperarError(
            await _cliente.EnviarAsync("/api/inventario/agregar", new { codigoProducto = "N100", unidades = 3 }), HttpStatusCode.BadRequest);

        Assert.Equal(3, error.Detalles.Length); // Nombre, categoría y precio.
    }

    [Fact]
    public async Task Agregar_ProductoNuevoConDatos_LoRegistra()
    {
        HttpResponseMessage respuesta = await _cliente.EnviarAsync("/api/inventario/agregar",
            new { codigoProducto = "n100", unidades = 3, nombre = "Galletas", categoria = "Snacks", precio = 850 });

        ResultadoAgregarDto resultado = await respuesta.LeerAsync<ResultadoAgregarDto>();
        Assert.True(resultado.ProductoNuevo);
        Assert.Equal("N100", resultado.Item.Codigo);
        Assert.Contains(await Obtener<ItemInventarioDto[]>("/api/inventario/local"), i => i.Codigo == "N100" && i.Cantidad == 3);
    }

    [Fact]
    public async Task Agregar_DatosInvalidos_400()
    {
        ErrorDto sinCodigo = await EsperarError(
            await _cliente.EnviarAsync("/api/inventario/agregar", new { unidades = 0 }), HttpStatusCode.BadRequest);
        Assert.Equal(2, sinCodigo.Detalles.Length);

        ErrorDto precioNegativo = await EsperarError(await _cliente.EnviarAsync("/api/inventario/agregar",
            new { codigoProducto = "N200", unidades = 1, nombre = "X", categoria = "Y", precio = -1 }), HttpStatusCode.BadRequest);
        Assert.Contains("negativo", precioNegativo.Error);

        await EsperarError(await _cliente.EnviarTextoAsync("/api/inventario/agregar", ""), HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------------ pedidos

    [Fact]
    public async Task Pedido_Aceptado_201YQuedaPendiente()
    {
        PedidoDto pedido = await RegistrarAceptado("heredia", cantidad: 3);

        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);
        Assert.Equal("Heredia", pedido.Destino);
        Assert.Equal(new[] { "SJO" }, pedido.SedesParticipantes);
        LineaPedidoDto linea = Assert.Single(pedido.Lineas);
        Assert.Equal(3, linea.Cantidad);
        Assert.False(string.IsNullOrWhiteSpace(linea.NombreProducto));

        PedidoDto[] pendientes = await Obtener<PedidoDto[]>("/api/pedidos/pendientes");
        Assert.Equal(pedido.Id, Assert.Single(pendientes).Id);
    }

    [Fact]
    public async Task Pedido_Invalido_400ConTodosLosErroresYSinPedido()
    {
        HttpResponseMessage respuesta = await _cliente.EnviarAsync("/api/pedidos",
            new { destino = "Marte", lineas = new object[] { new { codigoProducto = "P001", cantidad = 0 }, new { } } });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        ResultadoPedidoDto resultado = await respuesta.LeerAsync<ResultadoPedidoDto>();
        Assert.False(resultado.Aceptado);
        Assert.Null(resultado.Pedido);
        Assert.Equal(3, resultado.Errores.Length);
        Assert.Empty(await Obtener<PedidoDto[]>("/api/pedidos"));
    }

    [Fact]
    public async Task Pedido_DestinoInalcanzable_422CanceladoConExplicacion()
    {
        HttpResponseMessage respuesta = await _cliente.EnviarAsync("/api/pedidos",
            new { destino = "Cañas", lineas = new[] { new { codigoProducto = "P001", cantidad = 1 } } });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        ResultadoPedidoDto resultado = await respuesta.LeerAsync<ResultadoPedidoDto>();
        Assert.Equal(EstadoPedido.Cancelado, resultado.Pedido!.Estado);
        Assert.Contains("componente", resultado.Pedido.MotivoRechazo);

        PedidoDto cancelado = Assert.Single(await Obtener<PedidoDto[]>("/api/pedidos?estado=cancelado"));
        Assert.Equal(resultado.Pedido.Id, cancelado.Id);
    }

    [Fact]
    public async Task Pedido_CuerpoMalFormadoOVacio_400()
    {
        ErrorDto malFormado = await EsperarError(await _cliente.EnviarTextoAsync("/api/pedidos", "{malo"), HttpStatusCode.BadRequest);
        Assert.Contains("JSON", malFormado.Error);

        await EsperarError(await _cliente.EnviarTextoAsync("/api/pedidos", ""), HttpStatusCode.BadRequest);
        await EsperarError(await _cliente.EnviarTextoAsync("/api/pedidos", """{"destino": 5}"""), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Pedidos_FiltrosInvalidos_400()
    {
        ErrorDto estado = await EsperarError(await _cliente.GetAsync("/api/pedidos?estado=xyz"), HttpStatusCode.BadRequest);
        Assert.Contains("PendienteEntrega", estado.Error);
        await EsperarError(await _cliente.GetAsync("/api/pedidos?estado=7"), HttpStatusCode.BadRequest);
        await EsperarError(await _cliente.GetAsync("/api/pedidos?orden=raro"), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Pedidos_HistorialOrdenablePorFecha()
    {
        PedidoDto primero = await RegistrarAceptado("Heredia");
        PedidoDto segundo = await RegistrarAceptado("Cartago");

        PedidoDto[] recientes = await Obtener<PedidoDto[]>("/api/pedidos");
        PedidoDto[] antiguos = await Obtener<PedidoDto[]>("/api/pedidos?orden=asc");

        Assert.Equal(new[] { segundo.Id, primero.Id }, ClienteApi.Mapear(recientes, p => p.Id));
        Assert.Equal(new[] { primero.Id, segundo.Id }, ClienteApi.Mapear(antiguos, p => p.Id));
    }

    // ------------------------------------------------------------------ entregas

    [Fact]
    public async Task Entregas_PasoAPaso_ContinuaDesdeDondeQuedo()
    {
        await RegistrarAceptado("Cartago");
        await RegistrarAceptado("Heredia");

        SiguienteEntregaDto vista = await Obtener<SiguienteEntregaDto>("/api/entregas/siguiente");
        Assert.Equal("HayEntrega", vista.Estado);
        Assert.Equal("Heredia", vista.Parada!.Destino);
        Assert.Equal(new[] { "San José", "Heredia" }, vista.Parada.Camino);

        ResultadoEntregasDto primera = await (await _cliente.PostAsync("/api/entregas/entregar-siguiente", null)).LeerAsync<ResultadoEntregasDto>();
        Assert.Equal("Heredia", primera.UbicacionFinal);
        Assert.Equal(20, primera.TiempoTotalMinutos);
        Assert.Single(primera.Ventas);

        ResultadoEntregasDto segunda = await (await _cliente.EnviarAsync("/api/entregas/entregar-siguiente",
            new { desde = primera.UbicacionFinal, tiempoAcumulado = primera.TiempoTotalMinutos })).LeerAsync<ResultadoEntregasDto>();
        Assert.Equal("Cartago", segunda.UbicacionFinal);
        Assert.Equal(65, segunda.Paradas[0].TiempoTramoMinutos);
        Assert.Equal(85, segunda.TiempoTotalMinutos);

        ResultadoEntregasDto tercera = await (await _cliente.PostAsync("/api/entregas/entregar-siguiente", null)).LeerAsync<ResultadoEntregasDto>();
        Assert.False(tercera.HuboEntregas);
        Assert.Contains("No hay pedidos pendientes", tercera.Mensaje);
    }

    [Fact]
    public async Task Entregas_RecorridoCompleto_TiempoTotalYVentas()
    {
        await RegistrarAceptado("Limón", "P003", 2);
        await RegistrarAceptado("Heredia");
        await RegistrarAceptado("Cartago");

        PlanRecorridoDto plan = await Obtener<PlanRecorridoDto>("/api/entregas/plan");
        HttpResponseMessage respuesta = await _cliente.PostAsync("/api/entregas/recorrido-completo", null);
        ResultadoEntregasDto resultado = await respuesta.LeerAsync<ResultadoEntregasDto>();

        Assert.Equal(20 + 65 + 135, plan.TiempoTotalMinutos);
        Assert.Equal(plan.TiempoTotalMinutos, resultado.TiempoTotalMinutos);
        Assert.Equal(3, resultado.Paradas.Length);
        Assert.Equal(3, resultado.Ventas.Length);
        Assert.StartsWith("Recorrido completo", resultado.Mensaje);
        Assert.Empty(await Obtener<PedidoDto[]>("/api/pedidos/pendientes"));
    }

    [Fact]
    public async Task Entregas_ParametrosInvalidos_400()
    {
        ErrorDto ubicacion = await EsperarError(await _cliente.GetAsync("/api/entregas/siguiente?desde=Narnia"), HttpStatusCode.BadRequest);
        Assert.Contains("Narnia", ubicacion.Error);
        await EsperarError(await _cliente.GetAsync("/api/entregas/siguiente?acumulado=-1"), HttpStatusCode.BadRequest);
        await EsperarError(await _cliente.EnviarAsync("/api/entregas/entregar-siguiente", new { tiempoAcumulado = -5 }), HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------------ ventas y estadísticas

    [Fact]
    public async Task Estadisticas_SinVentas_ResultadosVaciosExplicitos()
    {
        HistorialVentasDto ventas = await Obtener<HistorialVentasDto>("/api/ventas");
        ProductoEstrellaDto estrella = await Obtener<ProductoEstrellaDto>("/api/estadisticas/producto-estrella");
        PeoresPedidosDto peores = await Obtener<PeoresPedidosDto>("/api/estadisticas/peores-pedidos");

        Assert.Equal(0m, ventas.IngresosTotales);
        Assert.Empty(ventas.Ventas);
        Assert.False(estrella.HayVentas);
        Assert.Empty(estrella.Productos);
        Assert.Equal(5, peores.Solicitados);
        Assert.Empty(peores.Peores);
    }

    [Fact]
    public async Task Estadisticas_DespuesDeEntregar()
    {
        await RegistrarAceptado("Heredia", "P001", 4);   // ₡5400 / 20 min = 270 ₡/min
        await RegistrarAceptado("Cartago", "P001", 1);   // ₡1350 / 65 min ≈ 20,77 ₡/min
        await RegistrarAceptado("San José", "P002", 1);  // Sin traslado.
        await _cliente.PostAsync("/api/entregas/recorrido-completo", null);

        HistorialVentasDto ventas = await Obtener<HistorialVentasDto>("/api/ventas?orden=asc");
        ProductoEstrellaDto estrella = await Obtener<ProductoEstrellaDto>("/api/estadisticas/producto-estrella");
        PeoresPedidosDto peores = await Obtener<PeoresPedidosDto>("/api/estadisticas/peores-pedidos?n=1");
        IngresoProductoDto[] ingresos = await Obtener<IngresoProductoDto[]>("/api/estadisticas/ingresos-por-producto");

        Assert.Equal(3, ventas.CantidadVentas);
        Assert.Equal(5 * 1350m + 1600m, ventas.IngresosTotales);
        Assert.Equal("P001", Assert.Single(estrella.Productos).Codigo);
        RendimientoPedidoDto peor = Assert.Single(peores.Peores);
        Assert.Equal("Cartago", peor.Destino);
        Assert.Equal(20.77m, peor.ColonesPorMinuto);
        Assert.Equal(2, peores.TotalEvaluados);
        Assert.True(Assert.Single(peores.SinTraslado).SinTraslado);
        Assert.Equal("P001", ingresos[0].Codigo);
    }

    [Fact]
    public async Task PeoresPedidos_NInvalido_400()
    {
        await EsperarError(await _cliente.GetAsync("/api/estadisticas/peores-pedidos?n=abc"), HttpStatusCode.BadRequest);
        await EsperarError(await _cliente.GetAsync("/api/estadisticas/peores-pedidos?n=0"), HttpStatusCode.BadRequest);
        await EsperarError(await _cliente.GetAsync("/api/ventas?orden=x"), HttpStatusCode.BadRequest);
    }
}

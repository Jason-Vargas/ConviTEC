using System;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Persistence;
using ConviTEC.Tests.Core;
using ConviTEC.Tests.Mensajeria;
using ConviTEC.Tests.Persistence;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConviTEC.Tests.Servicios;

/// <summary>
/// <see cref="ServicioEstadisticasGlobales"/> y <see cref="SincronizadorEstadisticas"/> con datos controlados: la sede local es
/// SJO (ventas y pedidos reales en un repositorio JSON temporal) y las demás llegan como instantáneas remotas, igual que por mensajes.
/// </summary>
public sealed class ServicioEstadisticasGlobalesTests : IDisposable
{
    private static readonly DateTime Base = new(2026, 3, 1, 8, 0, 0);

    private readonly EntornoPruebasPersistencia _entorno = new();
    private readonly RepositorioSedeJson _repositorio;
    private readonly RepositorioEstadisticasGlobalesJson _remotas;
    private readonly ServicioEstadisticasGlobales _globales;
    private readonly SincronizadorEstadisticas _sincronizador;

    public ServicioEstadisticasGlobalesTests()
    {
        _repositorio = _entorno.CrearRepositorio("SJO");
        _remotas = new RepositorioEstadisticasGlobalesJson("SJO", _entorno.Raiz);
        _globales = new ServicioEstadisticasGlobales(new ServicioEstadisticas(_repositorio), _remotas, RedDePrueba.CrearRedOficial());
        _sincronizador = new SincronizadorEstadisticas(_globales, _remotas, new RedEnMemoria().CrearBus("SJO"),
            NullLogger<SincronizadorEstadisticas>.Instance);
    }

    public void Dispose() => _entorno.Dispose();

    // ------------------------------------------------------------------ Auxiliares

    private void VentaLocal(string id, int minutoCreacion, double tiempoTraslado, string producto, int cantidad, decimal precio)
    {
        DateTime creacion = Base.AddMinutes(minutoCreacion);
        DateTime entrega = creacion.AddMinutes(30 + tiempoTraslado);
        var pedido = new Pedido(id, creacion, "SJO", "Heredia");
        pedido.AgregarLinea(new LineaPedido(producto, cantidad, precio, "SJO"));
        pedido.Confirmar();
        pedido.MarcarEntregado(tiempoTraslado, entrega);
        _repositorio.AgregarPedido(pedido);
        _repositorio.RegistrarVenta(new Venta(id, "SJO", entrega, new[] { new LineaVenta(producto, "Nombre " + producto, cantidad, precio) }));
    }

    private static IngresoProducto Ingreso(string producto, int unidades, decimal ingresos) => new(producto, "Nombre " + producto, unidades, ingresos);

    private static PedidoEntregadoSede Pedido(string id, int minutoCreacion, decimal monto, double tiempo) =>
        new(id, "Cartago", Base.AddMinutes(minutoCreacion), Base.AddMinutes(minutoCreacion + 60), monto, tiempo);

    private void Remota(string sede, DateTime fecha, IngresoProducto[] ingresos, params PedidoEntregadoSede[] pedidos) =>
        _remotas.ActualizarEstadisticasRemotas(new EstadisticasSede(sede, fecha, ingresos, pedidos));

    private static string[] Codigos(IngresoProductoGlobal[] productos)
    {
        var codigos = new string[productos.Length];
        for (int i = 0; i < productos.Length; i++)
        {
            codigos[i] = productos[i].CodigoProducto;
        }
        return codigos;
    }

    private static string[] Ids(RendimientoPedidoGlobal[] pedidos)
    {
        var ids = new string[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            ids[i] = pedidos[i].IdPedido;
        }
        return ids;
    }

    // ------------------------------------------------------------------ Sin ventas

    [Fact]
    public void SinVentasEnNingunaSede_ResultadosVaciosYExplicitos()
    {
        ResultadoIngresosGlobales ingresos = _globales.ObtenerIngresosPorProducto();
        ResultadoProductoEstrellaGlobal estrella = _globales.ObtenerProductoEstrella();
        ResultadoPeoresPedidosGlobales peores = _globales.ObtenerPeoresPedidos(5);

        Assert.False(ingresos.HayVentas);
        Assert.Equal(0m, ingresos.IngresosTotales);
        Assert.Empty(ingresos.ObtenerProductos());
        Assert.False(estrella.HayVentas);
        Assert.False(estrella.HayEmpate);
        Assert.Equal(0m, estrella.IngresosMaximos);
        Assert.Empty(estrella.ObtenerProductos());
        Assert.True(peores.EstaVacio);
        Assert.Equal(0, peores.TotalEvaluados);
    }

    // ------------------------------------------------------------------ Ingresos y producto estrella

    [Fact]
    public void Ingresos_SumanTodasLasSedesConDesglose()
    {
        VentaLocal("SJO-0001", 0, 20, "P001", 2, 1350m);                               // SJO: P001 = 2 700
        Remota("ALA", DateTime.UtcNow, new[] { Ingreso("P001", 1, 1350m), Ingreso("P002", 1, 3200m) });
        Remota("LIM", DateTime.UtcNow, new[] { Ingreso("P001", 3, 4050m) });

        ResultadoIngresosGlobales resultado = _globales.ObtenerIngresosPorProducto();
        IngresoProductoGlobal[] productos = resultado.ObtenerProductos();

        Assert.Equal(2700m + 1350m + 3200m + 4050m, resultado.IngresosTotales);
        Assert.Equal(new[] { "P001", "P002" }, Codigos(productos));
        Assert.Equal(6, productos[0].UnidadesVendidas);
        Assert.Equal(8100m, productos[0].Ingresos);
        AporteSede[] aportes = productos[0].ObtenerAportes();
        Assert.Equal(new[] { "ALA", "LIM", "SJO" }, new[] { aportes[0].CodigoSede, aportes[1].CodigoSede, aportes[2].CodigoSede });
        Assert.Equal(1350m, aportes[0].Ingresos);
        Assert.Equal(4050m, aportes[1].Ingresos);
        Assert.Equal(2700m, aportes[2].Ingresos);
        Assert.Single(productos[1].ObtenerAportes());
    }

    [Fact]
    public void ProductoEstrella_PuedeSerUnProductoQueNingunaSedeLideraSola()
    {
        VentaLocal("SJO-0001", 0, 20, "P001", 1, 1000m);                               // P001: 1 000 en SJO...
        Remota("ALA", DateTime.UtcNow, new[] { Ingreso("P001", 1, 1000m), Ingreso("P002", 1, 1500m) });   // ...y 1 000 en ALA.

        ResultadoProductoEstrellaGlobal estrella = _globales.ObtenerProductoEstrella();

        Assert.True(estrella.HayVentas);
        Assert.False(estrella.HayEmpate);
        Assert.Equal(new[] { "P001" }, Codigos(estrella.ObtenerProductos()));   // 2 000 > 1 500 (localmente ganaría P002 en ALA).
        Assert.Equal(2000m, estrella.IngresosMaximos);
    }

    [Fact]
    public void ProductoEstrella_EmpateDevuelveTodosPorCodigo()
    {
        VentaLocal("SJO-0001", 0, 20, "P003", 1, 3000m);
        Remota("ALA", DateTime.UtcNow, new[] { Ingreso("P002", 1, 3000m), Ingreso("P001", 1, 100m) });
        Remota("LIM", DateTime.UtcNow, new[] { Ingreso("P004", 1, 3000m) });

        ResultadoProductoEstrellaGlobal estrella = _globales.ObtenerProductoEstrella();

        Assert.True(estrella.HayEmpate);
        Assert.Equal(new[] { "P002", "P003", "P004" }, Codigos(estrella.ObtenerProductos()));
        Assert.Equal(3000m, estrella.IngresosMaximos);
    }

    [Fact]
    public void Ingresos_EmpateOrdenaPorCodigo()
    {
        Remota("ALA", DateTime.UtcNow, new[] { Ingreso("P009", 1, 500m), Ingreso("P002", 1, 500m), Ingreso("P005", 1, 900m) });

        Assert.Equal(new[] { "P005", "P002", "P009" }, Codigos(_globales.ObtenerIngresosPorProducto().ObtenerProductos()));
    }

    // ------------------------------------------------------------------ Peores pedidos

    [Fact]
    public void PeoresPedidos_CombinanTodasLasSedesIndicandoLaSede()
    {
        VentaLocal("SJO-0001", 0, 20, "P001", 2, 1350m);                                // 2 700 / 20 = 135
        Remota("ALA", DateTime.UtcNow, Array.Empty<IngresoProducto>(), Pedido("ALA-0001", 5, 1350m, 65));   // ≈ 20,77
        Remota("LIM", DateTime.UtcNow, Array.Empty<IngresoProducto>(), Pedido("LIM-0001", 6, 3200m, 135));  // ≈ 23,70

        ResultadoPeoresPedidosGlobales resultado = _globales.ObtenerPeoresPedidos(2);
        RendimientoPedidoGlobal[] peores = resultado.ObtenerPeores();

        Assert.Equal(new[] { "ALA-0001", "LIM-0001" }, Ids(peores));
        Assert.Equal(new[] { "ALA", "LIM" }, new[] { peores[0].CodigoSede, peores[1].CodigoSede });
        Assert.Equal(3, resultado.TotalEvaluados);
        Assert.Equal(1350m / 65m, peores[0].ColonesPorMinuto);
    }

    [Fact]
    public void PeoresPedidos_TiempoCeroQuedaFueraDelRankingYSeListaAparte()
    {
        VentaLocal("SJO-0001", 0, 0, "P001", 1, 1350m);                                  // Sin traslado en SJO.
        Remota("ALA", DateTime.UtcNow, Array.Empty<IngresoProducto>(), Pedido("ALA-0001", 5, 1350m, 0), Pedido("ALA-0002", 6, 900m, 30));

        ResultadoPeoresPedidosGlobales resultado = _globales.ObtenerPeoresPedidos(10);

        Assert.Equal(new[] { "ALA-0002" }, Ids(resultado.ObtenerPeores()));
        Assert.Equal(1, resultado.TotalEvaluados);
        RendimientoPedidoGlobal[] aparte = resultado.ObtenerSinTraslado();
        Assert.Equal(new[] { "SJO-0001", "ALA-0001" }, Ids(aparte));   // Más antiguo primero (minuto 0 y minuto 5).
        Assert.All(aparte, r =>
        {
            Assert.True(r.SinTraslado);
            Assert.Null(r.ColonesPorMinuto);
        });
    }

    [Fact]
    public void PeoresPedidos_EmpateDesempataPorAntiguedadLuegoSedeLuegoId()
    {
        VentaLocal("SJO-0005", 10, 10, "P001", 1, 1000m);                                // 100 ₡/min, creado en el minuto 10
        Remota("ALA", DateTime.UtcNow, Array.Empty<IngresoProducto>(),
            Pedido("ALA-0002", 10, 1000m, 10),                                           // Mismo minuto y rendimiento que SJO-0005
            Pedido("ALA-0001", 10, 1000m, 10),
            Pedido("ALA-0003", 5, 1000m, 10));                                           // Más antiguo
        Remota("LIM", DateTime.UtcNow, Array.Empty<IngresoProducto>(), Pedido("LIM-0001", 10, 1000m, 10));

        string[] ids = Ids(_globales.ObtenerPeoresPedidos(10).ObtenerPeores());

        Assert.Equal(new[] { "ALA-0003", "ALA-0001", "ALA-0002", "LIM-0001", "SJO-0005" }, ids);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void PeoresPedidos_CantidadInvalida_Lanza(int cantidad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _globales.ObtenerPeoresPedidos(cantidad));
    }

    [Fact]
    public void PeoresPedidos_MenosPedidosQueLaCantidad_DevuelveTodos()
    {
        Remota("ALA", DateTime.UtcNow, Array.Empty<IngresoProducto>(), Pedido("ALA-0001", 1, 1000m, 10));

        Assert.Single(_globales.ObtenerPeoresPedidos(50).ObtenerPeores());
    }

    // ------------------------------------------------------------------ Cobertura

    [Fact]
    public void Cobertura_IndicaQueSedesTienenDatosYCuandoLlegaron()
    {
        DateTime llegada = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        Remota("ALA", llegada, Array.Empty<IngresoProducto>());                          // Con datos aunque sin ventas.

        CoberturaSede[] cobertura = _globales.ObtenerCobertura();

        Assert.Equal(new[] { "ALA", "LIB", "LIM", "SJO" }, new[] { cobertura[0].CodigoSede, cobertura[1].CodigoSede, cobertura[2].CodigoSede, cobertura[3].CodigoSede });
        Assert.True(cobertura[0].TieneDatos);
        Assert.Equal(llegada, cobertura[0].FechaActualizacion);
        Assert.False(cobertura[1].TieneDatos);   // LIB apagada: no envió nada.
        Assert.Null(cobertura[1].FechaActualizacion);
        Assert.False(cobertura[2].TieneDatos);
        Assert.True(cobertura[3].EsLocal);
        Assert.True(cobertura[3].TieneDatos);
        Assert.Equal(cobertura.Length, _globales.ObtenerIngresosPorProducto().ObtenerCobertura().Length);
    }

    // ------------------------------------------------------------------ Instantánea local

    [Fact]
    public void InstantaneaLocal_IncluyeIngresosYPedidosConYSinTraslado()
    {
        VentaLocal("SJO-0001", 0, 20, "P001", 2, 1350m);
        VentaLocal("SJO-0002", 1, 0, "P002", 1, 3200m);

        EstadisticasSede instantanea = _globales.CrearInstantaneaLocal();

        Assert.Equal("SJO", instantanea.CodigoSede);
        Assert.Equal(2, instantanea.ObtenerIngresos().Length);
        PedidoEntregadoSede[] pedidos = instantanea.ObtenerPedidosEntregados();
        Assert.Equal(2, pedidos.Length);
        Assert.Contains(pedidos, p => p.IdPedido == "SJO-0002" && p.TiempoTrasladoMinutos == 0);
    }

    // ------------------------------------------------------------------ Recepción de mensajes

    private static MensajeSede Mensaje(string origen, DateTime timestamp, ActualizacionEstadisticasCarga carga) =>
        new(TipoMensaje.ActualizacionEstadisticas, Guid.NewGuid().ToString("N"), null, origen, null, timestamp, carga);

    private static ActualizacionEstadisticasCarga Carga(string producto, decimal ingresos, string? idPedido = null) => new()
    {
        IngresosPorProducto = new IngresoProductoPublicadoCarga?[]
        {
            new() { CodigoProducto = producto, NombreProducto = "Nombre " + producto, UnidadesVendidas = 1, Ingresos = ingresos },
        },
        PedidosEntregados = idPedido is null
            ? Array.Empty<PedidoEntregadoPublicadoCarga?>()
            : new PedidoEntregadoPublicadoCarga?[]
            {
                new() { IdPedido = idPedido, Destino = "Cartago", FechaCreacion = Base, FechaEntrega = Base.AddHours(1), Monto = ingresos, TiempoTrasladoMinutos = 10 },
            },
    };

    [Fact]
    public void Recibir_ReemplazaLaCopiaDeLaSedeConLaInstantaneaNueva()
    {
        _sincronizador.Recibir(Mensaje("ALA", new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc), Carga("P001", 1000m, "ALA-0001")), Carga("P001", 1000m, "ALA-0001"));
        ActualizacionEstadisticasCarga nueva = Carga("P002", 700m);
        _sincronizador.Recibir(Mensaje("ALA", new DateTime(2026, 3, 1, 11, 0, 0, DateTimeKind.Utc), nueva), nueva);

        Assert.True(_remotas.IntentarObtenerEstadisticasRemotas("ALA", out EstadisticasSede? copia));
        Assert.Equal("P002", Assert.Single(copia.ObtenerIngresos()).CodigoProducto);   // Instantánea completa, no delta.
        Assert.Empty(copia.ObtenerPedidosEntregados());
    }

    [Fact]
    public void Recibir_InstantaneaMasVieja_SeIgnora()
    {
        DateTime reciente = new(2026, 3, 1, 11, 0, 0, DateTimeKind.Utc);
        ActualizacionEstadisticasCarga actual = Carga("P001", 1000m);
        _sincronizador.Recibir(Mensaje("ALA", reciente, actual), actual);

        ActualizacionEstadisticasCarga vieja = Carga("P009", 5m);
        _sincronizador.Recibir(Mensaje("ALA", reciente.AddMinutes(-10), vieja), vieja);

        Assert.True(_remotas.IntentarObtenerEstadisticasRemotas("ALA", out EstadisticasSede? copia));
        Assert.Equal("P001", Assert.Single(copia.ObtenerIngresos()).CodigoProducto);
        Assert.Equal(reciente, copia.FechaActualizacion);
    }

    [Fact]
    public void Recibir_ConLaPropiaSedeComoOrigen_NoLaGuardaComoRemota()
    {
        ActualizacionEstadisticasCarga carga = Carga("P001", 1000m);

        _sincronizador.Recibir(Mensaje("SJO", DateTime.UtcNow, carga), carga);

        Assert.Empty(_remotas.ObtenerEstadisticasRemotas());
        Assert.False(_globales.ObtenerIngresosPorProducto().HayVentas);
    }

    [Fact]
    public void Recibir_OmiteRegistrosInvalidosORepetidosSinCaerse()
    {
        var carga = new ActualizacionEstadisticasCarga
        {
            IngresosPorProducto = new IngresoProductoPublicadoCarga?[]
            {
                new() { CodigoProducto = "P001", NombreProducto = "Arroz", UnidadesVendidas = 2, Ingresos = 2700m },
                null,
                new() { CodigoProducto = "  ", UnidadesVendidas = 1, Ingresos = 10m },
                new() { CodigoProducto = "P002", UnidadesVendidas = -1, Ingresos = 10m },
                new() { CodigoProducto = "P003", UnidadesVendidas = 1, Ingresos = -50m },
                new() { CodigoProducto = "p001", NombreProducto = "Repetido", UnidadesVendidas = 9, Ingresos = 9m },
            },
            PedidosEntregados = new PedidoEntregadoPublicadoCarga?[]
            {
                new() { IdPedido = "ALA-0001", Destino = "Cartago", FechaCreacion = Base, FechaEntrega = Base, Monto = 1000m, TiempoTrasladoMinutos = 10 },
                null,
                new() { IdPedido = "", Destino = "Cartago", Monto = 1m, TiempoTrasladoMinutos = 1 },
                new() { IdPedido = "ALA-0002", Destino = "", Monto = 1m, TiempoTrasladoMinutos = 1 },
                new() { IdPedido = "ALA-0003", Destino = "Cartago", Monto = -1m, TiempoTrasladoMinutos = 1 },
                new() { IdPedido = "ALA-0004", Destino = "Cartago", Monto = 1m, TiempoTrasladoMinutos = -5 },
                new() { IdPedido = "ALA-0005", Destino = "Cartago", Monto = 1m, TiempoTrasladoMinutos = double.NaN },
                new() { IdPedido = "ala-0001", Destino = "Heredia", Monto = 5m, TiempoTrasladoMinutos = 5 },
            },
        };

        _sincronizador.Recibir(Mensaje("ALA", DateTime.UtcNow, carga), carga);

        Assert.True(_remotas.IntentarObtenerEstadisticasRemotas("ALA", out EstadisticasSede? copia));
        IngresoProducto ingreso = Assert.Single(copia.ObtenerIngresos());
        Assert.Equal(("P001", 2700m), (ingreso.CodigoProducto, ingreso.Ingresos));
        PedidoEntregadoSede pedido = Assert.Single(copia.ObtenerPedidosEntregados());
        Assert.Equal(("ALA-0001", "Cartago"), (pedido.IdPedido, pedido.Destino));
    }

    [Fact]
    public void Desde_ReportaUnaAdvertenciaPorCadaRegistroOmitido()
    {
        var carga = new ActualizacionEstadisticasCarga
        {
            IngresosPorProducto = new IngresoProductoPublicadoCarga?[] { null, new() { CodigoProducto = "P001", Ingresos = 1m } },
            PedidosEntregados = new PedidoEntregadoPublicadoCarga?[] { null },
        };
        int advertencias = 0;

        EstadisticasSede sede = EstadisticasSede.Desde("ALA", DateTime.UtcNow, carga, _ => advertencias++);

        Assert.Equal(2, advertencias);
        Assert.Single(sede.ObtenerIngresos());
        Assert.Empty(sede.ObtenerPedidosEntregados());
    }

    [Fact]
    public void EstadisticasSede_RechazaDuplicadosYNulosEnElConstructor()
    {
        Assert.Throws<ArgumentException>(() => new EstadisticasSede("ALA", DateTime.UtcNow,
            new[] { Ingreso("P001", 1, 1m), Ingreso("P001", 1, 1m) }, Array.Empty<PedidoEntregadoSede>()));
        Assert.Throws<ArgumentException>(() => new EstadisticasSede("ALA", DateTime.UtcNow,
            Array.Empty<IngresoProducto>(), new[] { Pedido("ALA-0001", 0, 1m, 1), Pedido("ALA-0001", 1, 2m, 2) }));
        Assert.Throws<ArgumentException>(() => new EstadisticasSede(" ", DateTime.UtcNow, Array.Empty<IngresoProducto>(), Array.Empty<PedidoEntregadoSede>()));
    }
}

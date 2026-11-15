using System;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Persistence;
using ConviTEC.Tests.Persistence;

namespace ConviTEC.Tests.Servicios;

/// <summary>
/// Cálculos de <see cref="ServicioEstadisticas"/> con datos controlados: pedidos y ventas se arman a mano (fechas,
/// precios y tiempos exactos) y se guardan en un repositorio JSON real en una carpeta temporal.
/// </summary>
public sealed class ServicioEstadisticasTests : IDisposable
{
    private static readonly DateTime Base = new(2026, 3, 1, 8, 0, 0);

    private readonly EntornoPruebasPersistencia _entorno = new();
    private readonly RepositorioSedeJson _repositorio;
    private readonly ServicioEstadisticas _estadisticas;

    public ServicioEstadisticasTests()
    {
        _repositorio = _entorno.CrearRepositorio("SJO");
        _estadisticas = new ServicioEstadisticas(_repositorio);
    }

    public void Dispose() => _entorno.Dispose();

    // ------------------------------------------------------------------ Auxiliares

    private static LineaVenta L(string producto, int cantidad, decimal precio) => new(producto, "Nombre " + producto, cantidad, precio);

    /// <summary>Pedido entregado de SJO y su venta (mismas líneas), con fechas relativas a <see cref="Base"/>.</summary>
    private Pedido Entregado(string id, int minutoCreacion, double tiempoTraslado, params LineaVenta[] lineas)
    {
        DateTime creacion = Base.AddMinutes(minutoCreacion);
        DateTime entrega = creacion.AddMinutes(30 + tiempoTraslado);
        var pedido = new Pedido(id, creacion, "SJO", "Heredia");
        foreach (LineaVenta linea in lineas)
        {
            pedido.AgregarLinea(new LineaPedido(linea.CodigoProducto, linea.Cantidad, linea.PrecioUnitario, "SJO"));
        }
        pedido.Confirmar();
        pedido.MarcarEntregado(tiempoTraslado, entrega);
        _repositorio.AgregarPedido(pedido);
        _repositorio.RegistrarVenta(new Venta(id, "SJO", entrega, lineas));
        return pedido;
    }

    private Pedido Pendiente(string id, int minutoCreacion, string sedeReceptora = "SJO")
    {
        var pedido = new Pedido(id, Base.AddMinutes(minutoCreacion), sedeReceptora, "Cartago");
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1350m, "SJO"));
        pedido.Confirmar();
        _repositorio.AgregarPedido(pedido);
        return pedido;
    }

    private Pedido Cancelado(string id, int minutoCreacion)
    {
        var pedido = new Pedido(id, Base.AddMinutes(minutoCreacion), "SJO", "Cañas");
        pedido.Cancelar("Destino inalcanzable");
        _repositorio.AgregarPedido(pedido);
        return pedido;
    }

    private static string[] Ids(Pedido[] pedidos)
    {
        var ids = new string[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            ids[i] = pedidos[i].Id;
        }
        return ids;
    }

    private static string[] Ids(Venta[] ventas)
    {
        var ids = new string[ventas.Length];
        for (int i = 0; i < ventas.Length; i++)
        {
            ids[i] = ventas[i].IdPedido;
        }
        return ids;
    }

    private static string[] Ids(RendimientoPedido[] rendimientos)
    {
        var ids = new string[rendimientos.Length];
        for (int i = 0; i < rendimientos.Length; i++)
        {
            ids[i] = rendimientos[i].IdPedido;
        }
        return ids;
    }

    // ------------------------------------------------------------------ Sede sin datos

    [Fact]
    public void SinDatos_TodoVacioYSinExcepciones()
    {
        Assert.Empty(_estadisticas.ObtenerHistorialVentas());
        Assert.Empty(_estadisticas.ObtenerHistorialPedidos());
        Assert.Empty(_estadisticas.ObtenerPedidosPendientes());
        Assert.Empty(_estadisticas.ObtenerIngresosPorProducto());
        Assert.Equal(0m, _estadisticas.ObtenerIngresosTotales());

        ResultadoProductoEstrella estrella = _estadisticas.ObtenerProductoEstrella();
        Assert.False(estrella.HayVentas);
        Assert.False(estrella.HayEmpate);
        Assert.Null(estrella.Principal);
        Assert.Equal(0m, estrella.IngresosMaximos);
        Assert.Empty(estrella.ObtenerProductos());

        ResultadoPeoresPedidos peores = _estadisticas.ObtenerPeoresPedidos(3);
        Assert.True(peores.EstaVacio);
        Assert.Equal(0, peores.TotalEvaluados);
        Assert.Empty(peores.ObtenerPeores());
        Assert.Empty(peores.ObtenerSinTraslado());
    }

    [Fact]
    public void Constructor_RepositorioNulo_Lanza()
    {
        Assert.Throws<ArgumentNullException>(() => new ServicioEstadisticas(null!));
    }

    // ------------------------------------------------------------------ Historial de ventas

    [Fact]
    public void HistorialVentas_PorDefectoLasMasRecientesPrimero_YAscendenteSiSePide()
    {
        // Se registran desordenadas respecto a su fecha de entrega.
        Entregado("SJO-0002", 120, 10, L("P001", 1, 1350m));
        Entregado("SJO-0001", 0, 10, L("P001", 1, 1350m));
        Entregado("SJO-0003", 240, 10, L("P001", 1, 1350m));

        Assert.Equal(new[] { "SJO-0003", "SJO-0002", "SJO-0001" }, Ids(_estadisticas.ObtenerHistorialVentas()));
        Assert.Equal(new[] { "SJO-0001", "SJO-0002", "SJO-0003" }, Ids(_estadisticas.ObtenerHistorialVentas(OrdenFecha.Ascendente)));
    }

    [Fact]
    public void HistorialVentas_MismaFecha_DesempataPorIdDePedido()
    {
        Entregado("SJO-0005", 0, 10, L("P001", 1, 1350m));
        Entregado("SJO-0004", 0, 10, L("P002", 1, 1600m));

        Assert.Equal(new[] { "SJO-0004", "SJO-0005" }, Ids(_estadisticas.ObtenerHistorialVentas(OrdenFecha.Ascendente)));
        Assert.Equal(new[] { "SJO-0005", "SJO-0004" }, Ids(_estadisticas.ObtenerHistorialVentas(OrdenFecha.Descendente)));
    }

    [Fact]
    public void HistorialVentas_IncluyeProductosCantidadesPreciosYMontos()
    {
        Entregado("SJO-0001", 0, 20, L("P001", 3, 1350m), L("P002", 2, 1600.50m));

        Venta venta = Assert.Single(_estadisticas.ObtenerHistorialVentas());
        Assert.Equal(Base.AddMinutes(50), venta.Fecha);
        Assert.Equal(3 * 1350m + 2 * 1600.50m, venta.MontoTotal);
        LineaVenta[] lineas = venta.ObtenerLineas();
        Assert.Equal("P001", lineas[0].CodigoProducto);
        Assert.Equal(3, lineas[0].Cantidad);
        Assert.Equal(1350m, lineas[0].PrecioUnitario);
        Assert.Equal(3201m, lineas[1].Subtotal);
    }

    // ------------------------------------------------------------------ Historial de pedidos y pendientes

    [Fact]
    public void HistorialPedidos_TodosLosEstadosDeLaSede_SinLosDeOtraSede()
    {
        Entregado("SJO-0001", 0, 10, L("P001", 1, 1350m));
        Pendiente("SJO-0002", 60);
        Cancelado("SJO-0003", 30);
        Pendiente("LIM-0042", 90, sedeReceptora: "LIM"); // SJO solo participa; no es suyo.

        Assert.Equal(new[] { "SJO-0002", "SJO-0003", "SJO-0001" }, Ids(_estadisticas.ObtenerHistorialPedidos()));
        Assert.Equal(new[] { "SJO-0001", "SJO-0003", "SJO-0002" },
            Ids(_estadisticas.ObtenerHistorialPedidos(orden: OrdenFecha.Ascendente)));
    }

    [Fact]
    public void HistorialPedidos_FiltradoPorEstado()
    {
        Entregado("SJO-0001", 0, 10, L("P001", 1, 1350m));
        Cancelado("SJO-0002", 30);
        Cancelado("SJO-0003", 60);

        Assert.Equal(new[] { "SJO-0003", "SJO-0002" }, Ids(_estadisticas.ObtenerHistorialPedidos(EstadoPedido.Cancelado)));
        Assert.Empty(_estadisticas.ObtenerHistorialPedidos(EstadoPedido.Reservando));
    }

    [Fact]
    public void Pendientes_SoloPendienteEntrega_LosMasAntiguosPrimero()
    {
        Pendiente("SJO-0003", 200);
        Pendiente("SJO-0001", 10);
        Entregado("SJO-0002", 5, 10, L("P001", 1, 1350m));
        Cancelado("SJO-0004", 0);
        Pendiente("LIM-0001", 0, sedeReceptora: "LIM");

        Assert.Equal(new[] { "SJO-0001", "SJO-0003" }, Ids(_estadisticas.ObtenerPedidosPendientes()));
    }

    // ------------------------------------------------------------------ Ingresos totales

    [Fact]
    public void IngresosTotales_SumaTodasLasLineasDeTodasLasVentas()
    {
        Entregado("SJO-0001", 0, 10, L("P001", 2, 1350m), L("P003", 1, 3200m));
        Entregado("SJO-0002", 10, 10, L("P002", 4, 1600.50m));
        Pendiente("SJO-0003", 20);   // No entregado: no suma.

        Assert.Equal(2 * 1350m + 3200m + 4 * 1600.50m, _estadisticas.ObtenerIngresosTotales());
    }

    // ------------------------------------------------------------------ Producto estrella

    [Fact]
    public void ProductoEstrella_GanaPorIngresosNoPorUnidades()
    {
        Entregado("SJO-0001", 0, 10, L("P001", 10, 100m), L("P003", 1, 3200m)); // P001: 10 u = ₡1000; P003: 1 u = ₡3200.

        ResultadoProductoEstrella estrella = _estadisticas.ObtenerProductoEstrella();

        Assert.True(estrella.HayVentas);
        Assert.False(estrella.HayEmpate);
        Assert.Equal("P003", estrella.Principal!.CodigoProducto);
        Assert.Equal(3200m, estrella.IngresosMaximos);
        Assert.Equal(1, estrella.Principal.UnidadesVendidas);
    }

    [Fact]
    public void ProductoEstrella_AcumulaVariasVentasConPreciosDistintos()
    {
        Entregado("SJO-0001", 0, 10, L("P001", 2, 1000m), L("P002", 1, 2500m));
        Entregado("SJO-0002", 10, 10, L("P001", 1, 1200m));   // Cambió el precio: se respeta el de cada venta.
        Entregado("SJO-0003", 20, 10, L("P002", 1, 100m));

        ResultadoProductoEstrella estrella = _estadisticas.ObtenerProductoEstrella();

        IngresoProducto ganador = Assert.Single(estrella.ObtenerProductos());
        Assert.Equal("P001", ganador.CodigoProducto);                // ₡3200 frente a ₡2600 de P002.
        Assert.Equal(3200m, ganador.Ingresos);
        Assert.Equal(3, ganador.UnidadesVendidas);
    }

    [Fact]
    public void ProductoEstrella_Empate_DevuelveTodosLosEmpatadosPorCodigo()
    {
        Entregado("SJO-0001", 0, 10, L("P003", 1, 3000m), L("P001", 2, 1500m)); // Ambos ₡3000.
        Entregado("SJO-0002", 10, 10, L("P002", 1, 2999.99m));

        ResultadoProductoEstrella estrella = _estadisticas.ObtenerProductoEstrella();

        Assert.True(estrella.HayEmpate);
        Assert.Equal(3000m, estrella.IngresosMaximos);
        IngresoProducto[] empatados = estrella.ObtenerProductos();
        Assert.Equal(2, empatados.Length);
        Assert.Equal("P001", empatados[0].CodigoProducto);
        Assert.Equal("P003", empatados[1].CodigoProducto);
        Assert.Equal("P001", estrella.Principal!.CodigoProducto);
    }

    [Fact]
    public void ProductoEstrella_UnSoloProducto_EsEseProducto()
    {
        Entregado("SJO-0001", 0, 10, L("P002", 1, 1600.50m));

        ResultadoProductoEstrella estrella = _estadisticas.ObtenerProductoEstrella();

        Assert.Equal("P002", estrella.Principal!.CodigoProducto);
        Assert.Equal("Nombre P002", estrella.Principal.NombreProducto);
        Assert.False(estrella.HayEmpate);
    }

    [Fact]
    public void IngresosPorProducto_DeMayorAMenor_EmpateDesempatadoPorCodigo()
    {
        Entregado("SJO-0001", 0, 10, L("P004", 1, 500m), L("P002", 1, 2000m));
        Entregado("SJO-0002", 10, 10, L("P003", 2, 1000m), L("P001", 1, 500m));

        IngresoProducto[] ranking = _estadisticas.ObtenerIngresosPorProducto();

        Assert.Equal(4, ranking.Length);
        Assert.Equal("P002", ranking[0].CodigoProducto); // ₡2000
        Assert.Equal("P003", ranking[1].CodigoProducto); // ₡2000, empata con P002: decide el código.
        Assert.Equal("P001", ranking[2].CodigoProducto); // ₡500
        Assert.Equal("P004", ranking[3].CodigoProducto); // ₡500
        Assert.Equal(2, ranking[1].UnidadesVendidas);
    }

    // ------------------------------------------------------------------ Peores pedidos

    [Fact]
    public void PeoresPedidos_OrdenAscendentePorRendimiento_DevuelveLosNPeores()
    {
        Entregado("SJO-0001", 0, 20, L("P001", 2, 1350m));   // 2700 / 20  = 135
        Entregado("SJO-0002", 10, 135, L("P001", 3, 1350m)); // 4050 / 135 = 30
        Entregado("SJO-0003", 20, 65, L("P001", 1, 1300m));  // 1300 / 65  = 20
        Entregado("SJO-0004", 30, 50, L("P003", 5, 3200m));  // 16000 / 50 = 320

        ResultadoPeoresPedidos resultado = _estadisticas.ObtenerPeoresPedidos(2);

        RendimientoPedido[] peores = resultado.ObtenerPeores();
        Assert.Equal(new[] { "SJO-0003", "SJO-0002" }, Ids(peores));
        Assert.Equal(20m, peores[0].ColonesPorMinuto);
        Assert.Equal(1300m, peores[0].Monto);
        Assert.Equal(65, peores[0].TiempoTrasladoMinutos);
        Assert.Equal(30m, peores[1].ColonesPorMinuto);
        Assert.Equal(4, resultado.TotalEvaluados);
        Assert.False(resultado.EstaVacio);
    }

    [Fact]
    public void PeoresPedidos_NMayorQueLosDisponibles_DevuelveTodosOrdenados()
    {
        Entregado("SJO-0001", 0, 10, L("P001", 1, 1000m));  // 100
        Entregado("SJO-0002", 10, 10, L("P001", 1, 500m));  // 50

        Assert.Equal(new[] { "SJO-0002", "SJO-0001" }, Ids(_estadisticas.ObtenerPeoresPedidos(10).ObtenerPeores()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PeoresPedidos_CantidadNoPositiva_Lanza(int cantidad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _estadisticas.ObtenerPeoresPedidos(cantidad));
    }

    [Fact]
    public void PeoresPedidos_TiempoCero_FueraDelRankingPeroInformadoAparte()
    {
        Entregado("SJO-0001", 0, 0, L("P001", 1, 1350m));     // Entrega en la misma sede: sin traslado.
        Entregado("SJO-0002", 10, 30, L("P001", 1, 300m));    // 10 ₡/min
        Entregado("SJO-0003", 20, 0, L("P002", 1, 0m));       // Monto 0 y tiempo 0: tampoco se divide.

        ResultadoPeoresPedidos resultado = _estadisticas.ObtenerPeoresPedidos(5);

        RendimientoPedido unico = Assert.Single(resultado.ObtenerPeores());
        Assert.Equal("SJO-0002", unico.IdPedido);
        Assert.Equal(1, resultado.TotalEvaluados);

        RendimientoPedido[] sinTraslado = resultado.ObtenerSinTraslado();
        Assert.Equal(new[] { "SJO-0001", "SJO-0003" }, Ids(sinTraslado));
        Assert.All(sinTraslado, r =>
        {
            Assert.True(r.SinTraslado);
            Assert.Null(r.ColonesPorMinuto);
            Assert.Equal(0, r.TiempoTrasladoMinutos);
        });
        Assert.False(unico.SinTraslado);
    }

    [Fact]
    public void PeoresPedidos_SoloEntregasSinTraslado_RankingVacio()
    {
        Entregado("SJO-0001", 0, 0, L("P001", 1, 1350m));

        ResultadoPeoresPedidos resultado = _estadisticas.ObtenerPeoresPedidos(3);

        Assert.True(resultado.EstaVacio);
        Assert.Equal(0, resultado.TotalEvaluados);
        Assert.Single(resultado.ObtenerSinTraslado());
    }

    [Fact]
    public void PeoresPedidos_EmpateDeRendimiento_PrimeroElMasAntiguo()
    {
        Entregado("SJO-0003", 0, 10, L("P001", 1, 1000m));   // 100, creado primero.
        Entregado("SJO-0001", 50, 20, L("P001", 2, 1000m));  // 100, creado después.
        Entregado("SJO-0002", 50, 30, L("P001", 3, 1000m));  // 100, misma fecha que SJO-0001: decide el Id.
        Entregado("SJO-0004", 60, 10, L("P001", 1, 5000m));  // 500

        Assert.Equal(new[] { "SJO-0003", "SJO-0001", "SJO-0002" }, Ids(_estadisticas.ObtenerPeoresPedidos(3).ObtenerPeores()));
    }

    [Fact]
    public void PeoresPedidos_IgnoraNoEntregadosYPedidosDeOtraSede()
    {
        Entregado("SJO-0001", 0, 40, L("P001", 1, 4000m));   // 100
        Pendiente("SJO-0002", 10);
        Cancelado("SJO-0003", 20);
        var ajeno = new Pedido("LIM-0001", Base, "LIM", "Siquirres");
        ajeno.AgregarLinea(new LineaPedido("P001", 1, 1m, "SJO"));
        ajeno.Confirmar();
        ajeno.MarcarEntregado(100, Base.AddHours(2));         // 0,01 ₡/min: sería el peor, pero no es de SJO.
        _repositorio.AgregarPedido(ajeno);

        ResultadoPeoresPedidos resultado = _estadisticas.ObtenerPeoresPedidos(5);

        Assert.Equal(new[] { "SJO-0001" }, Ids(resultado.ObtenerPeores()));
        Assert.Equal(1, resultado.TotalEvaluados);
    }

    [Fact]
    public void PeoresPedidos_RendimientoConDecimales()
    {
        Entregado("SJO-0001", 0, 3, L("P001", 1, 1000m));     // 333,33… ₡/min

        RendimientoPedido rendimiento = Assert.Single(_estadisticas.ObtenerPeoresPedidos(1).ObtenerPeores());

        Assert.Equal(333.33m, decimal.Round(rendimiento.ColonesPorMinuto!.Value, 2));
    }

    // ------------------------------------------------------------------ Persistencia

    [Fact]
    public void TrasReiniciarLaSede_LasEstadisticasSeCalculanIgualDesdeLosArchivos()
    {
        Entregado("SJO-0001", 0, 20, L("P001", 2, 1350m));
        Entregado("SJO-0002", 10, 0, L("P003", 1, 3200m));
        Pendiente("SJO-0003", 20);

        var reiniciado = new ServicioEstadisticas(_entorno.CrearRepositorio("SJO"));

        Assert.Equal(2700m + 3200m, reiniciado.ObtenerIngresosTotales());
        Assert.Equal("P003", reiniciado.ObtenerProductoEstrella().Principal!.CodigoProducto);
        Assert.Equal(3, reiniciado.ObtenerHistorialPedidos().Length);
        Assert.Equal(new[] { "SJO-0003" }, Ids(reiniciado.ObtenerPedidosPendientes()));
        ResultadoPeoresPedidos peores = reiniciado.ObtenerPeoresPedidos(5);
        Assert.Equal(new[] { "SJO-0001" }, Ids(peores.ObtenerPeores()));
        Assert.Equal(new[] { "SJO-0002" }, Ids(peores.ObtenerSinTraslado()));
    }
}

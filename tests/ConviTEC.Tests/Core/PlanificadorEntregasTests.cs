using System;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Red;
using ConviTEC.Domain.Sedes;
using static ConviTEC.Tests.Core.RedDePrueba;

namespace ConviTEC.Tests.Core;

public class PlanificadorEntregasTests
{
    private readonly GrafoDistribucion _red = CrearRedOficial();
    private readonly PlanificadorEntregas _planificador;

    public PlanificadorEntregasTests()
    {
        _planificador = new PlanificadorEntregas(_red);
    }

    // ---------------- Recorrido completo ----------------

    [Fact]
    public void SinPendientes_RecorridoVacio()
    {
        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("SJO", Array.Empty<Pedido>());

        Assert.True(recorrido.EstaVacio);
        Assert.Equal(0, recorrido.TiempoTotalMinutos);
        Assert.Equal("San José", recorrido.UbicacionInicial);
        Assert.Equal("San José", recorrido.UbicacionFinal);
        Assert.Empty(recorrido.ObtenerNoEntregables());
    }

    [Fact]
    public void Greedy_EligeSiempreElDestinoMasCercanoYRecalculaDesdeAhi()
    {
        Pedido[] pendientes =
        {
            CrearPendiente("SJO-0001", "Limón"),
            CrearPendiente("SJO-0002", "Heredia"),
            CrearPendiente("SJO-0003", "Cartago"),
            CrearPendiente("SJO-0004", "Turrialba"),
        };

        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("SJO", pendientes);
        ParadaEntrega[] paradas = recorrido.ObtenerParadas();

        // San José → Heredia (20) → Cartago (65, vuelve por San José) → Turrialba (60) → Limón (75).
        Assert.Equal(4, paradas.Length);
        AfirmarParada(paradas[0], 1, "San José", "Heredia", 20, 20, new[] { "San José", "Heredia" });
        AfirmarParada(paradas[1], 2, "Heredia", "Cartago", 65, 85, new[] { "Heredia", "San José", "Cartago" });
        AfirmarParada(paradas[2], 3, "Cartago", "Turrialba", 60, 145, new[] { "Cartago", "Paraíso", "Turrialba" });
        AfirmarParada(paradas[3], 4, "Turrialba", "Limón", 75, 220, new[] { "Turrialba", "Limón" });
        Assert.Equal(220, recorrido.TiempoTotalMinutos);
        Assert.Equal("Limón", recorrido.UbicacionFinal);
        Assert.Equal(4, recorrido.CantidadPedidosEntregados);
        Assert.Equal("SJO-0002", paradas[0].ObtenerPedidos()[0].Id);
    }

    [Fact]
    public void DestinoRepetido_UnaSolaVisitaConTodosSusPedidos()
    {
        Pedido[] pendientes =
        {
            CrearPendiente("SJO-0001", "Heredia"),
            CrearPendiente("SJO-0002", "Cartago"),
            CrearPendiente("SJO-0003", "heredia "), // Mismo destino escrito distinto.
        };

        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("SJO", pendientes);
        ParadaEntrega[] paradas = recorrido.ObtenerParadas();

        Assert.Equal(2, paradas.Length);
        Assert.Equal("Heredia", paradas[0].Destino);
        Assert.Equal(2, paradas[0].CantidadPedidos);
        Assert.Equal("SJO-0001", paradas[0].ObtenerPedidos()[0].Id);
        Assert.Equal("SJO-0003", paradas[0].ObtenerPedidos()[1].Id);
        Assert.Equal("Cartago", paradas[1].Destino);
        Assert.Equal(3, recorrido.CantidadPedidosEntregados);
    }

    [Fact]
    public void Empate_GanaElDestinoConElPedidoMasAntiguo()
    {
        PlanificadorEntregas planificador = CrearPlanificadorEnEstrella();
        Pedido[] pendientes =
        {
            CrearPendiente("C-1", "Norte", FechaBase.AddHours(1)),
            CrearPendiente("C-2", "Sur", FechaBase), // Más antiguo.
        };

        ParadaEntrega[] paradas = planificador.PlanificarRecorrido("Centro", pendientes).ObtenerParadas();

        Assert.Equal("Sur", paradas[0].Destino);
        Assert.Equal(10, paradas[0].TiempoTramoMinutos);
        Assert.Equal("Norte", paradas[1].Destino);
        Assert.Equal(20, paradas[1].TiempoTramoMinutos); // Sur → Centro → Norte.
        Assert.Equal(new[] { "Sur", "Centro", "Norte" }, paradas[1].ObtenerCamino());
    }

    [Fact]
    public void Empate_ConMismaAntiguedad_DecideElNombreAlfabetico()
    {
        PlanificadorEntregas planificador = CrearPlanificadorEnEstrella();
        Pedido[] pendientes = { CrearPendiente("C-1", "Sur"), CrearPendiente("C-2", "Norte") };

        ParadaEntrega[] paradas = planificador.PlanificarRecorrido("Centro", pendientes).ObtenerParadas();

        Assert.Equal("Norte", paradas[0].Destino);
        Assert.Equal("Sur", paradas[1].Destino);
    }

    [Fact]
    public void DestinoInalcanzable_SeInformaYElRestoSeEntrega()
    {
        Pedido[] pendientes =
        {
            CrearPendiente("ALA-0001", "Cañas"),
            CrearPendiente("ALA-0002", "Heredia"),
        };

        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("ALA", pendientes);

        Assert.Single(recorrido.ObtenerParadas());
        Assert.Equal("Heredia", recorrido.ObtenerParadas()[0].Destino);
        PedidoNoEntregable noEntregable = Assert.Single(recorrido.ObtenerNoEntregables());
        Assert.Equal("ALA-0001", noEntregable.Pedido.Id);
        Assert.Equal(MotivoNoEntregable.DestinoInalcanzable, noEntregable.Motivo);
        Assert.Contains("Cañas", noEntregable.Detalle);
    }

    [Fact]
    public void DesdeLiberia_SoloSeAlcanzaCanas()
    {
        Pedido[] pendientes =
        {
            CrearPendiente("LIB-0001", "San José"),
            CrearPendiente("LIB-0002", "Cañas"),
        };

        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("LIB", pendientes);

        Assert.Single(recorrido.ObtenerParadas());
        Assert.Equal(65, recorrido.TiempoTotalMinutos);
        Assert.Equal("LIB-0001", recorrido.ObtenerNoEntregables()[0].Pedido.Id);
    }

    [Fact]
    public void DestinoDesconocido_SeInformaConSuMotivo()
    {
        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("SJO", new[] { CrearPendiente("SJO-0001", "Narnia") });

        Assert.True(recorrido.EstaVacio);
        PedidoNoEntregable noEntregable = Assert.Single(recorrido.ObtenerNoEntregables());
        Assert.Equal(MotivoNoEntregable.DestinoDesconocido, noEntregable.Motivo);
    }

    [Fact]
    public void DestinoEnLaMismaSede_TramoDeCeroMinutos()
    {
        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("SJO", new[] { CrearPendiente("SJO-0001", "San José") });

        ParadaEntrega parada = Assert.Single(recorrido.ObtenerParadas());
        Assert.Equal(0, parada.TiempoTramoMinutos);
        Assert.Equal(new[] { "San José" }, parada.ObtenerCamino());
    }

    [Fact]
    public void EntradasInvalidas_Lanzan()
    {
        var reservando = new Pedido("SJO-0009", FechaBase, "SJO", "Heredia");
        Pedido pendiente = CrearPendiente("SJO-0001", "Heredia");

        Assert.Throws<ArgumentNullException>(() => _planificador.PlanificarRecorrido("San José", null!));
        Assert.Throws<ArgumentException>(() => _planificador.PlanificarRecorrido("San José", new Pedido[] { null! }));
        Assert.Throws<ArgumentException>(() => _planificador.PlanificarRecorrido("San José", new[] { reservando }));
        Assert.Throws<ArgumentException>(() => _planificador.PlanificarRecorrido("San José", new[] { pendiente, pendiente }));
        Assert.Throws<ElementoNoEncontradoException>(() => _planificador.PlanificarRecorrido("Narnia", new[] { pendiente }));
        Assert.Throws<ElementoNoEncontradoException>(() => _planificador.PlanificarDesdeSede("XYZ", new[] { pendiente }));
        Assert.Throws<ArgumentNullException>(() => new PlanificadorEntregas(null!));
    }

    [Fact]
    public void Planificar_NoModificaLosPedidos()
    {
        Pedido pedido = CrearPendiente("SJO-0001", "Cartago");

        _planificador.PlanificarDesdeSede("SJO", new[] { pedido });

        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);
        Assert.Null(pedido.TiempoTrasladoMinutos);
    }

    // ---------------- Modo paso a paso ----------------

    [Fact]
    public void PasoAPaso_DevuelveSoloLaSiguienteParada()
    {
        Pedido[] pendientes = { CrearPendiente("SJO-0001", "Limón"), CrearPendiente("SJO-0002", "Heredia") };

        SiguienteEntrega siguiente = _planificador.CalcularSiguienteEntrega("San José", pendientes, tiempoAcumuladoPrevio: 100);

        Assert.True(siguiente.HayEntrega);
        Assert.Equal(EstadoSiguienteEntrega.HayEntrega, siguiente.Estado);
        Assert.Equal("Heredia", siguiente.Parada!.Destino);
        Assert.Equal(20, siguiente.Parada.TiempoTramoMinutos);
        Assert.Equal(120, siguiente.Parada.TiempoAcumuladoMinutos);
    }

    [Fact]
    public void PasoAPaso_SinPendientes()
    {
        SiguienteEntrega siguiente = _planificador.CalcularSiguienteEntrega("San José", Array.Empty<Pedido>());

        Assert.False(siguiente.HayEntrega);
        Assert.Equal(EstadoSiguienteEntrega.SinPendientes, siguiente.Estado);
        Assert.Null(siguiente.Parada);
    }

    [Fact]
    public void PasoAPaso_SoloDestinosInalcanzablesODesconocidos()
    {
        Pedido[] pendientes = { CrearPendiente("SJO-0001", "Cañas"), CrearPendiente("SJO-0002", "Narnia") };

        SiguienteEntrega siguiente = _planificador.CalcularSiguienteEntrega("San José", pendientes);

        Assert.Equal(EstadoSiguienteEntrega.SinDestinosAlcanzables, siguiente.Estado);
        Assert.Equal(2, siguiente.ObtenerNoEntregables().Length);
    }

    [Fact]
    public void PasoAPaso_TiempoPrevioNegativo_Lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _planificador.CalcularSiguienteEntrega("San José", Array.Empty<Pedido>(), -1));
    }

    [Fact]
    public void PasoAPaso_RepetidoHastaTerminar_CoincideConElRecorridoCompleto()
    {
        Pedido[] todos =
        {
            CrearPendiente("SJO-0001", "Limón"), CrearPendiente("SJO-0002", "Heredia"),
            CrearPendiente("SJO-0003", "Puntarenas"), CrearPendiente("SJO-0004", "Siquirres"),
            CrearPendiente("SJO-0005", "Orotina"), CrearPendiente("SJO-0006", "Heredia"),
        };
        ParadaEntrega[] esperado = _planificador.PlanificarDesdeSede("SJO", todos).ObtenerParadas();

        Pedido[] pendientes = todos;
        string ubicacion = "San José";
        int acumulado = 0;
        int paso = 0;
        SiguienteEntrega siguiente = _planificador.CalcularSiguienteEntrega(ubicacion, pendientes, acumulado);
        while (siguiente.HayEntrega)
        {
            ParadaEntrega parada = siguiente.Parada!;
            Assert.Equal(esperado[paso].Destino, parada.Destino);
            Assert.Equal(esperado[paso].TiempoTramoMinutos, parada.TiempoTramoMinutos);
            Assert.Equal(esperado[paso].TiempoAcumuladoMinutos, parada.TiempoAcumuladoMinutos);

            pendientes = QuitarEntregados(pendientes, parada.ObtenerPedidos());
            ubicacion = parada.Destino;
            acumulado = parada.TiempoAcumuladoMinutos;
            paso++;
            siguiente = _planificador.CalcularSiguienteEntrega(ubicacion, pendientes, acumulado);
        }

        Assert.Equal(esperado.Length, paso);
        Assert.Equal(EstadoSiguienteEntrega.SinPendientes, siguiente.Estado);
    }

    // ---------------- Registrar entregas ----------------

    [Fact]
    public void RegistrarEntregas_GuardaElTiempoDelTramoYLaFechaAcumulada()
    {
        Pedido heredia = CrearPendiente("SJO-0001", "Heredia");
        Pedido cartago = CrearPendiente("SJO-0002", "Cartago");
        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("SJO", new[] { cartago, heredia });
        DateTime salida = FechaBase.AddHours(2);

        PlanificadorEntregas.RegistrarEntregas(recorrido, salida);

        Assert.Equal(EstadoPedido.Entregado, heredia.Estado);
        Assert.Equal(20, heredia.TiempoTrasladoMinutos);
        Assert.Equal(salida.AddMinutes(20), heredia.FechaEntrega);
        Assert.Equal(65, cartago.TiempoTrasladoMinutos);          // Tramo Heredia → Cartago...
        Assert.Equal(salida.AddMinutes(85), cartago.FechaEntrega); // ...pero llega al minuto 85.
    }

    [Fact]
    public void RegistrarEntregas_SiUnPedidoCambioDeEstado_NoAplicaNinguna()
    {
        Pedido heredia = CrearPendiente("SJO-0001", "Heredia");
        Pedido cartago = CrearPendiente("SJO-0002", "Cartago");
        RecorridoEntregas recorrido = _planificador.PlanificarDesdeSede("SJO", new[] { heredia, cartago });
        cartago.Cancelar("Cliente desistió");

        Assert.Throws<InvalidOperationException>(() => PlanificadorEntregas.RegistrarEntregas(recorrido, FechaBase.AddHours(1)));
        Assert.Equal(EstadoPedido.PendienteEntrega, heredia.Estado);
        Assert.Null(heredia.TiempoTrasladoMinutos);
    }

    // ---------------- Utilidades ----------------

    /// <summary>Red en estrella: Norte y Sur a 10 minutos de Centro (empate).</summary>
    private static PlanificadorEntregas CrearPlanificadorEnEstrella()
    {
        var grafo = new GrafoDistribucion();
        grafo.AgregarRuta(new Ruta("E1", "Centro", "Norte", 10));
        grafo.AgregarRuta(new Ruta("E2", "Centro", "Sur", 10));
        grafo.RegistrarSede(new Sede("CEN", "Centro", "Centro"));
        return new PlanificadorEntregas(grafo);
    }

    private static void AfirmarParada(ParadaEntrega parada, int numero, string origen, string destino, int tramo,
        int acumulado, string[] camino)
    {
        Assert.Equal(numero, parada.Numero);
        Assert.Equal(origen, parada.Origen);
        Assert.Equal(destino, parada.Destino);
        Assert.Equal(tramo, parada.TiempoTramoMinutos);
        Assert.Equal(acumulado, parada.TiempoAcumuladoMinutos);
        Assert.Equal(camino, parada.ObtenerCamino());
    }

    private static Pedido[] QuitarEntregados(Pedido[] pendientes, Pedido[] entregados)
    {
        int quedan = 0;
        var resultado = new Pedido[pendientes.Length];
        foreach (Pedido pedido in pendientes)
        {
            bool entregado = false;
            foreach (Pedido otro in entregados)
            {
                entregado |= ReferenceEquals(pedido, otro);
            }
            if (!entregado)
            {
                resultado[quedan++] = pedido;
            }
        }
        var recortado = new Pedido[quedan];
        for (int i = 0; i < quedan; i++)
        {
            recortado[i] = resultado[i];
        }
        return recortado;
    }
}

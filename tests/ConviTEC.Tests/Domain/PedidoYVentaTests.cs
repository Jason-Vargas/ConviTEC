using System;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;

namespace ConviTEC.Tests.Domain;

public class LineaPedidoTests
{
    [Fact]
    public void ConstructorValido_CalculaSubtotal()
    {
        var linea = new LineaPedido("p001", 3, 1350m, "lim");

        Assert.Equal("P001", linea.CodigoProducto);
        Assert.Equal("LIM", linea.SedeOrigen);
        Assert.Equal(4050m, linea.Subtotal);
    }

    [Theory]
    [InlineData("", 1, 10, "LIM")]
    [InlineData("P001", 0, 10, "LIM")]
    [InlineData("P001", -1, 10, "LIM")]
    [InlineData("P001", 1, -10, "LIM")]
    [InlineData("P001", 1, 10, "")]
    public void DatosInvalidos_Lanzan(string codigo, int cantidad, int precio, string sede)
    {
        Assert.ThrowsAny<ArgumentException>(() => new LineaPedido(codigo, cantidad, precio, sede));
    }
}

public class PedidoTests
{
    private static readonly DateTime Creacion = new(2026, 11, 7, 10, 0, 0);

    private static Pedido CrearPedido() => new("sjo-0001", Creacion, "sjo", "Cartago");

    [Fact]
    public void PedidoNuevo_EnReservandoYSinLineas()
    {
        Pedido pedido = CrearPedido();

        Assert.Equal("SJO-0001", pedido.Id);
        Assert.Equal("SJO", pedido.SedeReceptora);
        Assert.Equal("Cartago", pedido.DestinoEntrega);
        Assert.Equal(EstadoPedido.Reservando, pedido.Estado);
        Assert.Equal(0, pedido.CantidadLineas);
        Assert.Equal(0m, pedido.MontoTotal);
        Assert.Empty(pedido.ObtenerSedesParticipantes());
        Assert.Null(pedido.MotivoRechazo);
        Assert.Null(pedido.TiempoTrasladoMinutos);
        Assert.Null(pedido.FechaEntrega);
    }

    [Theory]
    [InlineData("", "SJO", "Cartago")]
    [InlineData("SJO-1", " ", "Cartago")]
    [InlineData("SJO-1", "SJO", "")]
    public void ConstructorInvalido_Lanza(string id, string sede, string destino)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Pedido(id, Creacion, sede, destino));
    }

    [Fact]
    public void LineaPartidaEnVariasSedes_SePermiteYSumaCantidades()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 6, 1000m, "SJO"));
        pedido.AgregarLinea(new LineaPedido("P001", 4, 1000m, "ALA"));
        pedido.AgregarLinea(new LineaPedido("P003", 1, 3200m, "SJO"));

        Assert.Equal(3, pedido.CantidadLineas);
        Assert.Equal(10, pedido.CantidadTotalDe("p001"));
        Assert.Equal(0, pedido.CantidadTotalDe("P999"));
        Assert.Equal(13200m, pedido.MontoTotal);
        Assert.Equal(new[] { "SJO", "ALA" }, pedido.ObtenerSedesParticipantes());
    }

    [Fact]
    public void MismaCombinacionProductoSede_SeRechaza()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 6, 1000m, "SJO"));

        Assert.Throws<ArgumentException>(() => pedido.AgregarLinea(new LineaPedido("p001", 2, 1000m, "sjo")));
        Assert.Equal(1, pedido.CantidadLineas);
    }

    [Fact]
    public void EliminarLinea_ExistenteEInexistente()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 6, 1000m, "SJO"));

        Assert.False(pedido.EliminarLinea("P001", "LIM"));
        Assert.True(pedido.EliminarLinea("p001", "sjo"));
        Assert.Equal(0, pedido.CantidadLineas);
    }

    [Fact]
    public void Confirmar_SinLineas_Lanza()
    {
        Assert.Throws<InvalidOperationException>(() => CrearPedido().Confirmar());
    }

    [Fact]
    public void FlujoCompleto_ReservandoConfirmadoEntregado()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 2, 1000m, "SJO"));
        pedido.Confirmar();
        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);

        DateTime entrega = Creacion.AddHours(2);
        pedido.MarcarEntregado(95.5, entrega);

        Assert.Equal(EstadoPedido.Entregado, pedido.Estado);
        Assert.Equal(95.5, pedido.TiempoTrasladoMinutos);
        Assert.Equal(entrega, pedido.FechaEntrega);
    }

    [Fact]
    public void RestaurarEstado_DeshaceUnaEntregaYUnaCancelacion()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 2, 1000m, "SJO"));
        pedido.Confirmar();
        EstadoGuardadoPedido pendiente = pedido.CapturarEstado();

        pedido.MarcarEntregado(95.5, Creacion.AddHours(2));
        Assert.Equal(EstadoPedido.Entregado, pedido.Estado);
        pedido.RestaurarEstado(pendiente);

        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);
        Assert.Null(pedido.TiempoTrasladoMinutos);
        Assert.Null(pedido.FechaEntrega);
        Assert.Null(pedido.MotivoRechazo);

        pedido.Cancelar("Sin stock");
        pedido.RestaurarEstado(pendiente);
        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);
        Assert.Null(pedido.MotivoRechazo);
        pedido.MarcarEntregado(10, Creacion.AddHours(1));   // Sigue siendo un pedido utilizable.
        Assert.Equal(EstadoPedido.Entregado, pedido.Estado);
    }

    [Fact]
    public void NoSeModificanLineasDespuesDeConfirmar()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 2, 1000m, "SJO"));
        pedido.Confirmar();

        Assert.Throws<TransicionEstadoInvalidaException>(() => pedido.AgregarLinea(new LineaPedido("P002", 1, 10m, "SJO")));
        Assert.Throws<TransicionEstadoInvalidaException>(() => pedido.EliminarLinea("P001", "SJO"));
    }

    [Fact]
    public void Cancelar_DesdeReservandoYDesdePendiente_RegistraMotivo()
    {
        Pedido reservando = CrearPedido();
        reservando.Cancelar("Sin stock en ninguna sede");
        Assert.Equal(EstadoPedido.Cancelado, reservando.Estado);
        Assert.Equal("Sin stock en ninguna sede", reservando.MotivoRechazo);

        Pedido pendiente = CrearPedido();
        pendiente.AgregarLinea(new LineaPedido("P001", 1, 1m, "SJO"));
        pendiente.Confirmar();
        pendiente.Cancelar("Cliente desistió");
        Assert.Equal(EstadoPedido.Cancelado, pendiente.Estado);
    }

    [Fact]
    public void Cancelar_SinMotivo_Lanza()
    {
        Pedido pedido = CrearPedido();

        Assert.Throws<ArgumentException>(() => pedido.Cancelar("  "));
        Assert.Equal(EstadoPedido.Reservando, pedido.Estado);
    }

    [Fact]
    public void TransicionesDesdeEstadosFinales_Lanzan()
    {
        Pedido cancelado = CrearPedido();
        cancelado.Cancelar("x");
        Assert.Throws<TransicionEstadoInvalidaException>(() => cancelado.Confirmar());
        Assert.Throws<TransicionEstadoInvalidaException>(() => cancelado.Cancelar("otra vez"));
        Assert.Throws<TransicionEstadoInvalidaException>(() => cancelado.MarcarEntregado(1, Creacion));

        Pedido entregado = CrearPedido();
        entregado.AgregarLinea(new LineaPedido("P001", 1, 1m, "SJO"));
        entregado.Confirmar();
        entregado.MarcarEntregado(10, Creacion);
        var excepcion = Assert.Throws<TransicionEstadoInvalidaException>(() => entregado.Cancelar("tarde"));
        Assert.Equal(EstadoPedido.Entregado, excepcion.EstadoActual);
    }

    [Fact]
    public void Entregar_SinConfirmar_Lanza()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1m, "SJO"));

        Assert.Throws<TransicionEstadoInvalidaException>(() => pedido.MarcarEntregado(10, Creacion));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Entregar_TiempoInvalido_Lanza(double minutos)
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1m, "SJO"));
        pedido.Confirmar();

        Assert.Throws<ArgumentOutOfRangeException>(() => pedido.MarcarEntregado(minutos, Creacion));
        Assert.Equal(EstadoPedido.PendienteEntrega, pedido.Estado);
    }

    [Fact]
    public void Entregar_FechaAnteriorALaCreacion_Lanza()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1m, "SJO"));
        pedido.Confirmar();

        Assert.Throws<ArgumentException>(() => pedido.MarcarEntregado(5, Creacion.AddMinutes(-1)));
    }

    [Fact]
    public void ObtenerDetalle_DevuelveCopia()
    {
        Pedido pedido = CrearPedido();
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1m, "SJO"));

        LineaPedido[] copia = pedido.ObtenerDetalle();
        copia[0] = null!;

        Assert.NotNull(pedido.ObtenerDetalle()[0]);
    }
}

public class VentaTests
{
    [Fact]
    public void VentaValida_CalculaTotales()
    {
        var venta = new Venta("sjo-0001", "sjo", new DateTime(2026, 11, 7), new[]
        {
            new LineaVenta("P001", "Arroz", 2, 1350m),
            new LineaVenta("P003", "Café", 1, 3200m),
        });

        Assert.Equal("SJO-0001", venta.IdPedido);
        Assert.Equal("SJO", venta.CodigoSede);
        Assert.Equal(2, venta.CantidadLineas);
        Assert.Equal(3, venta.CantidadArticulos);
        Assert.Equal(5900m, venta.MontoTotal);
    }

    [Fact]
    public void VentaSinLineas_Lanza()
    {
        Assert.Throws<ArgumentException>(() => new Venta("SJO-1", "SJO", DateTime.Now, Array.Empty<LineaVenta>()));
        Assert.Throws<ArgumentNullException>(() => new Venta("SJO-1", "SJO", DateTime.Now, null!));
        Assert.Throws<ArgumentException>(() => new Venta("SJO-1", "SJO", DateTime.Now, new LineaVenta[] { null! }));
    }

    [Theory]
    [InlineData("", "Arroz", 1, 10)]
    [InlineData("P001", "", 1, 10)]
    [InlineData("P001", "Arroz", 0, 10)]
    [InlineData("P001", "Arroz", 1, -1)]
    public void LineaVentaInvalida_Lanza(string codigo, string nombre, int cantidad, int precio)
    {
        Assert.ThrowsAny<ArgumentException>(() => new LineaVenta(codigo, nombre, cantidad, precio));
    }
}

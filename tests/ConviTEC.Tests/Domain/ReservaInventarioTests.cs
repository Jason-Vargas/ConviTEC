using System;
using ConviTEC.Domain.Inventarios;

namespace ConviTEC.Tests.Domain;

public class ReservaInventarioTests
{
    private static readonly DateTime Fecha = new(2026, 11, 7, 12, 0, 0, DateTimeKind.Utc);

    private static ReservaInventario Nueva() =>
        new("sjo-0001", "sjo", new[] { new LineaReserva("p001", 3), new LineaReserva("P002", 1) }, Fecha);

    [Fact]
    public void Nueva_EnEstadoReservadaConCodigosNormalizados()
    {
        ReservaInventario reserva = Nueva();

        Assert.Equal("SJO-0001", reserva.IdPedido);
        Assert.Equal("SJO", reserva.SedeCoordinadora);
        Assert.Equal(EstadoReserva.Reservada, reserva.Estado);
        Assert.Equal(2, reserva.CantidadLineas);
        Assert.Equal("P001", reserva.ObtenerLineas()[0].CodigoProducto);
        Assert.False(reserva.EsLapida);
    }

    [Fact]
    public void Confirmar_YLiberar_DevuelvenInstanciasNuevas()
    {
        ReservaInventario reserva = Nueva();

        ReservaInventario confirmada = reserva.Confirmar(Fecha.AddMinutes(1));
        ReservaInventario liberada = reserva.Liberar(Fecha.AddMinutes(2), " timeout ");

        Assert.Equal(EstadoReserva.Reservada, reserva.Estado); // La original no cambia.
        Assert.Equal(EstadoReserva.Confirmada, confirmada.Estado);
        Assert.Equal(Fecha.AddMinutes(1), confirmada.FechaActualizacion);
        Assert.Equal(Fecha, confirmada.FechaCreacion);
        Assert.Equal(EstadoReserva.Liberada, liberada.Estado);
        Assert.Equal("timeout", liberada.Motivo);
    }

    [Fact]
    public void TransicionesDesdeEstadosFinales_Lanzan()
    {
        ReservaInventario confirmada = Nueva().Confirmar(Fecha);
        ReservaInventario liberada = Nueva().Liberar(Fecha, null);

        Assert.Throws<InvalidOperationException>(() => confirmada.Liberar(Fecha, null));
        Assert.Throws<InvalidOperationException>(() => confirmada.Confirmar(Fecha));
        Assert.Throws<InvalidOperationException>(() => liberada.Confirmar(Fecha));
    }

    [Fact]
    public void Lapida_LiberadaSinLineas()
    {
        ReservaInventario lapida = ReservaInventario.CrearLapida("ALA-1", "ALA", Fecha, "llegó antes la liberación");

        Assert.True(lapida.EsLapida);
        Assert.Equal(0, lapida.CantidadLineas);
    }

    [Fact]
    public void DatosInvalidos_Lanzan()
    {
        Assert.Throws<ArgumentException>(() => new ReservaInventario("SJO-1", "SJO", Array.Empty<LineaReserva>(), Fecha));
        Assert.Throws<ArgumentNullException>(() => new ReservaInventario("SJO-1", "SJO", null!, Fecha));
        Assert.Throws<ArgumentException>(() => new ReservaInventario("SJO-1", "SJO", new LineaReserva[] { null! }, Fecha));
        Assert.Throws<ArgumentException>(() => new ReservaInventario("SJO-1", "SJO",
            new[] { new LineaReserva("P001", 1), new LineaReserva("p001", 2) }, Fecha));
        Assert.ThrowsAny<ArgumentException>(() => new ReservaInventario("", "SJO", new[] { new LineaReserva("P001", 1) }, Fecha));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LineaReserva("P001", 0));
        Assert.Throws<ArgumentException>(() => ReservaInventario.Restaurar("SJO-1", "SJO", Array.Empty<LineaReserva>(),
            EstadoReserva.Reservada, Fecha, Fecha, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReservaInventario.Restaurar("SJO-1", "SJO",
            new[] { new LineaReserva("P001", 1) }, (EstadoReserva)42, Fecha, Fecha, null));
    }
}

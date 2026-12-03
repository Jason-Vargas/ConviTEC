using System;
using ConviTEC.Core.Entregas;

namespace ConviTEC.Tests.Core;

/// <summary>Salidas diarias configurables (11:00 y 15:00): próxima salida, validación y límites.</summary>
public sealed class HorarioSalidasTests
{
    private static readonly HorarioSalidas Horario = HorarioSalidas.Desde(new[] { "11:00", "15:00" });
    private static readonly DateTime Dia = new(2026, 12, 2);

    [Fact]
    public void AntesDeLas11_LaProximaEsLaDeLas11DeHoy()
    {
        Assert.Equal(Dia.AddHours(11), Horario.ProximaSalida(Dia.AddHours(8).AddMinutes(30)));
        Assert.Equal(Dia.AddHours(11), Horario.ProximaSalida(Dia));   // Medianoche.
    }

    [Fact]
    public void EntreLas11YLas15_LaProximaEsLaDeLas15DeHoy()
    {
        Assert.Equal(Dia.AddHours(15), Horario.ProximaSalida(Dia.AddHours(11).AddMinutes(1)));
        Assert.Equal(Dia.AddHours(15), Horario.ProximaSalida(Dia.AddHours(13)));
    }

    [Fact]
    public void DespuesDeLas15_LaProximaEsLaDeLas11DelDiaSiguiente()
    {
        Assert.Equal(Dia.AddDays(1).AddHours(11), Horario.ProximaSalida(Dia.AddHours(15).AddMinutes(1)));
        Assert.Equal(Dia.AddDays(1).AddHours(11), Horario.ProximaSalida(Dia.AddHours(23).AddMinutes(59)));
    }

    [Fact]
    public void ExactamenteALaHoraDeSalida_ElloMismoEsLaProxima()
    {
        Assert.Equal(Dia.AddHours(11), Horario.ProximaSalida(Dia.AddHours(11)));
        Assert.Equal(Dia.AddHours(15), Horario.ProximaSalida(Dia.AddHours(15)));
    }

    [Fact]
    public void ProximasSalidas_ListaEnOrdenCronologicoCruzandoDias()
    {
        DateTime[] salidas = Horario.ProximasSalidas(Dia.AddHours(12), 4);

        Assert.Equal(new[] { Dia.AddHours(15), Dia.AddDays(1).AddHours(11), Dia.AddDays(1).AddHours(15), Dia.AddDays(2).AddHours(11) }, salidas);
    }

    [Fact]
    public void LasHorasSeOrdenanAunqueSeConfiguren_AlReves()
    {
        HorarioSalidas alReves = HorarioSalidas.Desde(new[] { "15:00", "11:00", "7:30" });

        Assert.Equal(new[] { "07:30", "11:00", "15:00" }, alReves.ObtenerTextos());
        Assert.Equal(3, alReves.CantidadPorDia);
    }

    [Fact]
    public void ElHorarioEsConfigurable_OtraHoraOtraCantidad()
    {
        var unaSola = HorarioSalidas.Desde(new[] { "09:15" });

        Assert.Equal(Dia.AddDays(1).AddHours(9).AddMinutes(15), unaSola.ProximaSalida(Dia.AddHours(10)));
    }

    [Fact]
    public void EsSalidaProgramada_SoloHorasConfiguradasConSegundosEnCero()
    {
        Assert.True(Horario.EsSalidaProgramada(Dia.AddHours(11)));
        Assert.True(Horario.EsSalidaProgramada(Dia.AddDays(3).AddHours(15)));
        Assert.False(Horario.EsSalidaProgramada(Dia.AddHours(12)));
        Assert.False(Horario.EsSalidaProgramada(Dia.AddHours(11).AddSeconds(1)));
        Assert.False(Horario.EsSalidaProgramada(Dia.AddHours(11).AddMilliseconds(5)));
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("11:60")]
    [InlineData("once")]
    [InlineData("")]
    [InlineData("   ")]
    public void HoraInvalida_LanzaConMensajeClaro(string texto)
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(() => HorarioSalidas.Desde(new[] { "11:00", texto }));

        Assert.Contains("HH:mm", ex.Message);
    }

    [Fact]
    public void SinSalidasOConDuplicadas_Lanza()
    {
        Assert.Throws<ArgumentException>(() => HorarioSalidas.Desde(null));
        Assert.Throws<ArgumentException>(() => HorarioSalidas.Desde(Array.Empty<string>()));
        ArgumentException repetida = Assert.Throws<ArgumentException>(() => HorarioSalidas.Desde(new[] { "11:00", "11:00" }));
        Assert.Contains("repetida", repetida.Message);
        Assert.Throws<ArgumentNullException>(() => new HorarioSalidas(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => Horario.ProximasSalidas(Dia, 0));
    }
}

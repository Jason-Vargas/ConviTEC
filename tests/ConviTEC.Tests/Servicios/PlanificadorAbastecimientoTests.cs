using System;
using System.Threading.Tasks;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Pedidos;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Tests.Mensajeria;

namespace ConviTEC.Tests.Servicios;

/// <summary>Estrategia de abastecimiento aislada (con disponibilidades reales tomadas del catálogo global de SJO).</summary>
public sealed class PlanificadorAbastecimientoTests : IAsyncLifetime
{
    private readonly EntornoSedes _entorno = new();
    private SedePrueba _sjo = null!;

    public async Task InitializeAsync()
    {
        _sjo = _entorno.Sede("SJO");
        _entorno.Sede("ALA");
        SedePrueba lim = _entorno.Sede("LIM");
        await lim.Inventario.AgregarUnidadesAsync("P001", 5); // LIM queda con 15 de P001: más que ALA (10).
        await _entorno.SincronizarTodasAsync();
    }

    public Task DisposeAsync()
    {
        _entorno.Dispose();
        return Task.CompletedTask;
    }

    private PlanAbastecimiento Planificar(string producto, int cantidad)
    {
        Assert.True(_sjo.Inventario.IntentarObtenerDisponibilidad(producto, out DisponibilidadProducto? disponibilidad));
        return PlanificadorAbastecimiento.Planificar("SJO", new[] { new LineaSolicitud(producto, cantidad) }, new[] { disponibilidad });
    }

    [Fact]
    public void AlcanzaConLoLocal_SoloParticipaLaSedeLocal()
    {
        PlanAbastecimiento plan = Planificar("P001", 10);

        Assert.True(plan.Suficiente);
        Assert.Equal(new[] { "SJO" }, plan.ObtenerSedes());
    }

    [Fact]
    public void Faltante_SeTomaPrimeroDeLaSedeConMasDisponibilidad()
    {
        PlanAbastecimiento plan = Planificar("P001", 30); // 10 SJO + 15 LIM (la mayor) + 5 ALA.

        LineaPedido[] lineas = plan.ObtenerLineas();
        Assert.Equal(3, lineas.Length);
        Assert.Equal(("SJO", 10), (lineas[0].SedeOrigen, lineas[0].Cantidad));
        Assert.Equal(("LIM", 15), (lineas[1].SedeOrigen, lineas[1].Cantidad));
        Assert.Equal(("ALA", 5), (lineas[2].SedeOrigen, lineas[2].Cantidad));
        Assert.Equal(new[] { "ALA", "LIM", "SJO" }, plan.ObtenerSedes());
        Assert.Equal(3, plan.ObtenerAsignaciones().Length);
    }

    [Fact]
    public void TodasLasSedesConDatosPuedenAportar_LaRedNoLimitaElAbastecimiento()
    {
        // 10 SJO + 15 LIM + 10 ALA = 35 en total; se piden 35: participan las tres.
        Assert.True(Planificar("P001", 35).Suficiente);

        // 36 supera el stock global: se rechaza explicando cuánto hay en total.
        PlanAbastecimiento insuficiente = Planificar("P001", 36);
        Assert.False(insuficiente.Suficiente);
        Assert.Contains("se piden 36, hay 35 disponibles en las demás sedes y la local", insuficiente.Motivo);
    }

    [Fact]
    public void NoAlcanza_PlanInsuficienteConExplicacion()
    {
        PlanAbastecimiento plan = Planificar("P002", 16); // 5 + 5 + 5.

        Assert.False(plan.Suficiente);
        Assert.Contains("se piden 16, hay 15", plan.Motivo);
        Assert.Empty(plan.ObtenerLineas());
        Assert.Empty(plan.ObtenerAsignaciones());
    }

    [Fact]
    public void ArgumentosInvalidos_Lanzan()
    {
        Assert.Throws<ArgumentNullException>(() => PlanificadorAbastecimiento.Planificar("SJO", null!, Array.Empty<DisponibilidadProducto>()));
        Assert.Throws<ArgumentException>(() => PlanificadorAbastecimiento.Planificar("SJO",
            new[] { new LineaSolicitud("P001", 1) }, Array.Empty<DisponibilidadProducto>()));
    }
}

using System;
using System.Threading.Tasks;
using ConviTEC.Core.Inventario;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Tests.Mensajeria;

namespace ConviTEC.Tests.Servicios;

public sealed class ServicioInventarioTests : IAsyncLifetime
{
    private readonly EntornoSedes _entorno = new();
    private SedePrueba _sjo = null!;
    private SedePrueba _ala = null!;

    public async Task InitializeAsync()
    {
        _sjo = _entorno.Sede("SJO");
        _ala = _entorno.Sede("ALA");
        _entorno.Sede("LIM");
        await _entorno.SincronizarTodasAsync();
    }

    public Task DisposeAsync()
    {
        _entorno.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public void ConsultarInventarioLocal_OrdenadoPorCodigo()
    {
        ItemInventario[] inventario = _sjo.Inventario.ConsultarInventarioLocal();

        Assert.Equal(2, inventario.Length);
        Assert.Equal("P001", inventario[0].CodigoProducto);
        Assert.Equal("P002", inventario[1].CodigoProducto);
    }

    [Fact]
    public async Task AgregarUnidades_PersisteYLasDemasSedesVenElCambio()
    {
        ItemInventario actualizado = await _sjo.Inventario.AgregarUnidadesAsync("p001", 5);

        Assert.Equal(15, actualizado.Cantidad);
        Assert.Equal(15, _entorno.Reiniciar("SJO").Cantidad("P001"));
        Assert.True(_ala.Repositorio.IntentarObtenerInventarioRemoto("SJO", out InventarioRemoto? copia));
        Assert.Equal(15, copia.DisponibleDe("P001"));
    }

    [Fact]
    public async Task AgregarUnidadesDeProductoQueSoloTieneOtraSede_LoRegistraConLosDatosDelCatalogo()
    {
        ItemInventario nuevo = await _sjo.Inventario.AgregarUnidadesAsync("P003", 6);

        Assert.Equal("Pan bon", nuevo.Producto.Nombre);
        Assert.Equal(1800m, nuevo.Producto.Precio);
        Assert.Equal(6, _sjo.Cantidad("P003"));
    }

    [Fact]
    public async Task AgregarUnidades_EntradasInvalidas()
    {
        await Assert.ThrowsAsync<ElementoNoEncontradoException>(() => _sjo.Inventario.AgregarUnidadesAsync("P999", 1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _sjo.Inventario.AgregarUnidadesAsync("P001", 0));
        await Assert.ThrowsAsync<ArgumentException>(() => _sjo.Inventario.AgregarUnidadesAsync(" ", 1));
        Assert.Equal(10, _sjo.Cantidad("P001"));
    }

    [Fact]
    public async Task RegistrarProductoNuevo_YRechazarCodigosExistentes()
    {
        ItemInventario tortillas = await _sjo.Inventario.RegistrarProductoNuevoAsync(
            new Producto("P100", "Tortillas", "Paquete de 10", "Panadería", 900m), 20);

        Assert.Equal(20, tortillas.Cantidad);
        Assert.True(_ala.Repositorio.IntentarObtenerInventarioRemoto("SJO", out InventarioRemoto? copia));
        Assert.Equal(20, copia.DisponibleDe("P100"));

        await Assert.ThrowsAsync<ClaveDuplicadaException>(() =>
            _sjo.Inventario.RegistrarProductoNuevoAsync(new Producto("P003", "Otro", null, "X", 1m), 1)); // Ya existe en LIM.
        await Assert.ThrowsAsync<ClaveDuplicadaException>(() =>
            _sjo.Inventario.RegistrarProductoNuevoAsync(new Producto("P001", "Otro", null, "X", 1m), 1)); // Ya existe local.
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _sjo.Inventario.RegistrarProductoNuevoAsync(new Producto("P200", "X", null, "X", 1m), -1));
    }

    [Fact]
    public void CatalogoGlobal_DisponibilidadPorSedeConDatosLocalesYRemotos()
    {
        DisponibilidadProducto[] catalogo = _sjo.Inventario.ObtenerCatalogoGlobal();

        Assert.Equal(new[] { "P001", "P002", "P003" }, Codigos(catalogo));
        Assert.Equal(30, catalogo[0].TotalDisponible);
        Assert.Equal(4, catalogo[2].TotalDisponible);
        Assert.Equal(4, catalogo[2].DisponibleEn("LIM"));
        Assert.Equal(0, catalogo[2].DisponibleEn("SJO"));

        DisponibilidadSede[] porSede = catalogo[2].ObtenerPorSede();
        Assert.Equal(new[] { "ALA", "LIB", "LIM", "SJO" }, CodigosSede(porSede)); // Todas las sedes de la red.
        Assert.False(porSede[1].TieneDatos);   // LIB nunca reportó (no está encendida).
        Assert.True(porSede[2].TieneDatos);
        Assert.NotNull(porSede[2].FechaActualizacion);
        Assert.True(porSede[3].EsLocal);
        Assert.Null(porSede[3].FechaActualizacion);
    }

    [Fact]
    public void CatalogoGlobal_SinCopiasRemotas_SoloProductosLocales()
    {
        using var otro = new EntornoSedes();
        SedePrueba sola = otro.Sede("ALA");

        DisponibilidadProducto[] catalogo = sola.Inventario.ObtenerCatalogoGlobal();

        Assert.Equal(new[] { "P001", "P002" }, Codigos(catalogo));
        Assert.False(sola.Inventario.IntentarObtenerDisponibilidad("P003", out _));
        Assert.False(sola.Inventario.IntentarObtenerDisponibilidad(" ", out _));
    }

    private static string[] Codigos(DisponibilidadProducto[] catalogo)
    {
        var codigos = new string[catalogo.Length];
        for (int i = 0; i < catalogo.Length; i++)
        {
            codigos[i] = catalogo[i].Producto.Codigo;
        }
        return codigos;
    }

    private static string[] CodigosSede(DisponibilidadSede[] sedes)
    {
        var codigos = new string[sedes.Length];
        for (int i = 0; i < sedes.Length; i++)
        {
            codigos[i] = sedes[i].CodigoSede;
        }
        return codigos;
    }
}

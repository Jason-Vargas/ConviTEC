using System;
using System.Text.Json;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Web.Api;
using ConviTEC.Web.Api.Dtos;
using ConviTEC.Web.Configuracion;
using Microsoft.AspNetCore.Http;

namespace ConviTEC.Tests.Web;

/// <summary>Piezas del borde de la API sin servidor: atajos de línea de comandos, parámetros y traducción de errores.</summary>
public sealed class BordeApiTests
{
    // ------------------------------------------------------------------ ArgumentosSede

    [Fact]
    public void Argumentos_AtajosSeTraducenAClavesDeConfiguracion()
    {
        string[] resultado = ArgumentosSede.Traducir(new[] { "--sede", "SJO", "--PUERTO=5103", "--rabbit", "192.168.1.50", "--otro=1" });

        Assert.Equal(new[] { "--ConviTEC:CodigoSede=SJO", "--ConviTEC:PuertoHttp=5103", "--ConviTEC:RabbitMQ:Host=192.168.1.50", "--otro=1" }, resultado);
    }

    [Fact]
    public void Argumentos_SinAtajos_QuedanIguales()
    {
        string[] originales = { "--ConviTEC:CodigoSede=LIM", "--urls", "http://localhost:1" };

        Assert.Equal(originales, ArgumentosSede.Traducir(originales));
        Assert.Empty(ArgumentosSede.Traducir(Array.Empty<string>()));
    }

    [Theory]
    [InlineData("--sede")]
    [InlineData("--sede", "--puerto", "5101")]
    public void Argumentos_AtajoSinValor_Lanza(params string[] argumentos)
    {
        var error = Assert.Throws<InvalidOperationException>(() => ArgumentosSede.Traducir(argumentos));
        Assert.Contains("--sede", error.Message);
    }

    // ------------------------------------------------------------------ LectorParametros

    [Theory]
    [InlineData(null, OrdenFecha.Descendente)]
    [InlineData("", OrdenFecha.Descendente)]
    [InlineData("asc", OrdenFecha.Ascendente)]
    [InlineData(" Ascendente ", OrdenFecha.Ascendente)]
    [InlineData("DESC", OrdenFecha.Descendente)]
    public void Orden_ValoresValidos(string? valor, OrdenFecha esperado)
    {
        Assert.Equal(esperado, LectorParametros.Orden(valor));
    }

    [Fact]
    public void Orden_Invalido_Lanza()
    {
        Assert.Throws<SolicitudInvalidaException>(() => LectorParametros.Orden("arriba"));
    }

    [Fact]
    public void Estado_PorNombreSinDistinguirMayusculas_YRechazaNumeros()
    {
        Assert.Null(LectorParametros.Estado(null));
        Assert.Equal(EstadoPedido.PendienteEntrega, LectorParametros.Estado("pendienteentrega"));
        Assert.Throws<SolicitudInvalidaException>(() => LectorParametros.Estado("1"));
        Assert.Throws<SolicitudInvalidaException>(() => LectorParametros.Estado("Perdido"));
    }

    [Fact]
    public void Entero_PorDefectoRangoYFormato()
    {
        Assert.Equal(5, LectorParametros.Entero(null, "n", 5, 1, 10));
        Assert.Equal(10, LectorParametros.Entero(" 10 ", "n", 5, 1, 10));
        Assert.Throws<SolicitudInvalidaException>(() => LectorParametros.Entero("11", "n", 5, 1, 10));
        Assert.Throws<SolicitudInvalidaException>(() => LectorParametros.Entero("0", "n", 5, 1, 10));
        Assert.Throws<SolicitudInvalidaException>(() => LectorParametros.Entero("2.5", "n", 5, 1, 10));
    }

    // ------------------------------------------------------------------ ManejadorErroresApi.Traducir

    [Fact]
    public void Errores_CadaExcepcionTieneSuCodigoHttp()
    {
        Assert.Equal(StatusCodes.Status400BadRequest, ManejadorErroresApi.Traducir(new SolicitudInvalidaException("x", "a", "b")).Estado);
        Assert.Equal(StatusCodes.Status400BadRequest, ManejadorErroresApi.Traducir(new JsonException("x")).Estado);
        Assert.Equal(StatusCodes.Status404NotFound, ManejadorErroresApi.Traducir(new ElementoNoEncontradoException("x")).Estado);
        Assert.Equal(StatusCodes.Status409Conflict, ManejadorErroresApi.Traducir(new ClaveDuplicadaException("P001")).Estado);
        Assert.Equal(StatusCodes.Status409Conflict,
            ManejadorErroresApi.Traducir(new TransicionEstadoInvalidaException("SJO-0001", EstadoPedido.Entregado, "cancelar")).Estado);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, ManejadorErroresApi.Traducir(new ComunicacionNoDisponibleException("caído")).Estado);
        Assert.Equal(StatusCodes.Status500InternalServerError, ManejadorErroresApi.Traducir(new ErrorPersistenciaException("disco")).Estado);
        Assert.Equal(StatusCodes.Status500InternalServerError, ManejadorErroresApi.Traducir(new InvalidOperationException("¿?")).Estado);
    }

    [Fact]
    public void Errores_SolicitudInvalidaConservaLosDetalles()
    {
        ErrorDto error = ManejadorErroresApi.Traducir(new SolicitudInvalidaException("Datos inválidos", "uno", "dos"));

        Assert.Equal("Datos inválidos", error.Error);
        Assert.Equal(new[] { "uno", "dos" }, error.Detalles);
    }

    [Fact]
    public void Errores_ArgumentoSinNombreDeParametroNiValorActual()
    {
        ErrorDto error = ManejadorErroresApi.Traducir(new ArgumentOutOfRangeException("unidades", -3, "Las unidades deben ser positivas."));

        Assert.Equal(StatusCodes.Status400BadRequest, error.Estado);
        Assert.Equal("Las unidades deben ser positivas.", error.Error);
    }

    [Fact]
    public void Errores_InesperadoNoExponeDetallesInternos()
    {
        ErrorDto error = ManejadorErroresApi.Traducir(new NullReferenceException("detalle interno"));

        Assert.DoesNotContain("detalle interno", error.Error);
        Assert.Empty(error.Detalles);
    }
}

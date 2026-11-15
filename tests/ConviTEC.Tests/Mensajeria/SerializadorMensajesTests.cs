using System;
using System.Text;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Messaging.Serializacion;

namespace ConviTEC.Tests.Mensajeria;

public class SerializadorMensajesTests
{
    private static MensajeSede IdaYVuelta(MensajeSede original) =>
        SerializadorMensajes.Deserializar(SerializadorMensajes.Serializar(original));

    [Fact]
    public void SolicitudReserva_IdaYVuelta_ConservaSobreYPayload()
    {
        MensajeSede original = MensajeSede.Crear("SJO", "LIM", new SolicitudReservaCarga
        {
            IdPedido = "SJO-0001",
            Lineas = new LineaSolicitadaCarga?[] { new() { CodigoProducto = "P001", Cantidad = 3 }, new() { CodigoProducto = "P003", Cantidad = 1 } },
        });

        MensajeSede copia = IdaYVuelta(original);

        Assert.Equal(TipoMensaje.SolicitudReserva, copia.Tipo);
        Assert.Equal(original.IdMensaje, copia.IdMensaje);
        Assert.Null(copia.IdCorrelacion);
        Assert.Equal("SJO", copia.SedeOrigen);
        Assert.Equal("LIM", copia.SedeDestino);
        Assert.Equal(original.Timestamp, copia.Timestamp);
        SolicitudReservaCarga carga = copia.ObtenerCarga<SolicitudReservaCarga>();
        Assert.Equal("SJO-0001", carga.IdPedido);
        Assert.Equal(2, carga.Lineas.Length);
        Assert.Equal(3, carga.Lineas[0]!.Cantidad);
    }

    [Fact]
    public void RespuestaReserva_ConservaCorrelacionYDetalle()
    {
        MensajeSede original = MensajeSede.Crear("LIM", "SJO", new RespuestaReservaCarga
        {
            IdPedido = "SJO-0001", Aceptada = false, Motivo = "Stock insuficiente en LIM",
            Lineas = new ResultadoLineaCarga?[] { new() { CodigoProducto = "P001", CantidadSolicitada = 9, CantidadDisponible = 2 } },
        }, idCorrelacion: "sol-123");

        MensajeSede copia = IdaYVuelta(original);
        RespuestaReservaCarga carga = copia.ObtenerCarga<RespuestaReservaCarga>();

        Assert.Equal("sol-123", copia.IdCorrelacion);
        Assert.False(carga.Aceptada);
        Assert.Equal("Stock insuficiente en LIM", carga.Motivo);
        Assert.Equal(2, carga.Lineas[0]!.CantidadDisponible);
    }

    [Fact]
    public void DifusionDeInventarioYSincronizacion_SinDestino()
    {
        MensajeSede inventario = IdaYVuelta(MensajeSede.Crear("ALA", null, new ActualizacionInventarioCarga
        {
            Existencias = new ExistenciaPublicadaCarga?[] { new() { CodigoProducto = "P016", Nombre = "Cajeta de leche", Categoria = "Dulces", Precio = 1100.50m, CantidadDisponible = 25 } },
        }));
        MensajeSede sincronizacion = IdaYVuelta(MensajeSede.Crear("ALA", null, new SolicitudSincronizacionCarga()));

        Assert.True(inventario.EsDifusion);
        ExistenciaPublicadaCarga existencia = inventario.ObtenerCarga<ActualizacionInventarioCarga>().Existencias[0]!;
        Assert.Equal("Cajeta de leche", existencia.Nombre);
        Assert.Equal(1100.50m, existencia.Precio);
        Assert.Equal(TipoMensaje.SolicitudSincronizacion, sincronizacion.Tipo);
        Assert.IsType<SolicitudSincronizacionCarga>(sincronizacion.Carga);
    }

    [Fact]
    public void ConfirmarYLiberar_IdaYVuelta()
    {
        Assert.Equal("SJO-9", IdaYVuelta(MensajeSede.Crear("SJO", "ALA", new ConfirmarReservaCarga { IdPedido = "SJO-9" }))
            .ObtenerCarga<ConfirmarReservaCarga>().IdPedido);
        Assert.Equal("timeout", IdaYVuelta(MensajeSede.Crear("SJO", "ALA", new LiberarReservaCarga { IdPedido = "SJO-9", Motivo = "timeout" }))
            .ObtenerCarga<LiberarReservaCarga>().Motivo);
    }

    [Fact]
    public void Json_UsaLosNombresDeCampoAcordados()
    {
        string json = Encoding.UTF8.GetString(SerializadorMensajes.Serializar(
            MensajeSede.Crear("SJO", "LIM", new ConfirmarReservaCarga { IdPedido = "SJO-1" }, "corr-1")));

        foreach (string campo in new[] { "\"tipo\":\"ConfirmarReserva\"", "\"idMensaje\"", "\"idCorrelacion\":\"corr-1\"",
                     "\"sedeOrigen\":\"SJO\"", "\"sedeDestino\":\"LIM\"", "\"timestamp\"", "\"payload\":{\"idPedido\":\"SJO-1\"}" })
        {
            Assert.Contains(campo, json);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("esto no es json")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("{\"tipo\":\"Inventado\",\"idMensaje\":\"1\",\"sedeOrigen\":\"SJO\",\"payload\":{}}")]
    [InlineData("{\"tipo\":\"ConfirmarReserva\",\"idMensaje\":\"1\",\"sedeOrigen\":\"SJO\"}")]
    [InlineData("{\"tipo\":\"ConfirmarReserva\",\"idMensaje\":\"1\",\"sedeOrigen\":\"SJO\",\"payload\":[]}")]
    [InlineData("{\"tipo\":\"ConfirmarReserva\",\"sedeOrigen\":\"SJO\",\"payload\":{}}")]
    [InlineData("{\"tipo\":\"ConfirmarReserva\",\"idMensaje\":\"1\",\"payload\":{}}")]
    [InlineData("{\"tipo\":\"SolicitudReserva\",\"idMensaje\":\"1\",\"sedeOrigen\":\"SJO\",\"payload\":{\"lineas\":[{\"cantidad\":\"muchas\"}]}}")]
    [InlineData("{\"tipo\":\"ConfirmarReserva\",\"idMensaje\":\"1\",\"sedeOrigen\":\"SJO\",\"timestamp\":\"ayer\",\"payload\":{}}")]
    public void MensajesMalFormados_LanzanMensajeMalFormado(string contenido)
    {
        Assert.Throws<MensajeMalFormadoException>(() => SerializadorMensajes.Deserializar(Encoding.UTF8.GetBytes(contenido)));
    }

    [Fact]
    public void Describir_RecortaContenidosLargos()
    {
        string largo = new string('x', 1000);

        Assert.Equal(301, SerializadorMensajes.Describir(Encoding.UTF8.GetBytes(largo)).Length);
        Assert.Equal("corto", SerializadorMensajes.Describir(Encoding.UTF8.GetBytes("corto")));
    }

    [Fact]
    public void Sobre_CargaQueNoCorrespondeAlTipo_Lanza()
    {
        Assert.Throws<ArgumentException>(() => new MensajeSede(TipoMensaje.ConfirmarReserva, "1", null, "SJO", null, DateTime.UtcNow,
            new LiberarReservaCarga()));
        Assert.Throws<ArgumentException>(() => MensajeSede.Crear(" ", null, new SolicitudSincronizacionCarga()));
        Assert.Throws<InvalidOperationException>(() =>
            MensajeSede.Crear("SJO", null, new SolicitudSincronizacionCarga()).ObtenerCarga<ConfirmarReservaCarga>());
    }
}

using System;
using System.Text;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Messaging.Serializacion;

namespace ConviTEC.Tests.Mensajeria;

/// <summary>Roundtrip y bordes del mensaje ActualizacionEstadisticas en <see cref="SerializadorMensajes"/>.</summary>
public class SerializadorEstadisticasTests
{
    [Fact]
    public void ActualizacionEstadisticas_IdaYVuelta_ConservaTodosLosDatos()
    {
        var fechaCreacion = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);
        MensajeSede original = MensajeSede.Crear("ALA", null, new ActualizacionEstadisticasCarga
        {
            IngresosPorProducto = new IngresoProductoPublicadoCarga?[]
            {
                new() { CodigoProducto = "P001", NombreProducto = "Arroz 1 kg", UnidadesVendidas = 4, Ingresos = 5400.75m },
                new() { CodigoProducto = "P002", NombreProducto = "Café", UnidadesVendidas = 1, Ingresos = 3200m },
            },
            PedidosEntregados = new PedidoEntregadoPublicadoCarga?[]
            {
                new() { IdPedido = "ALA-0001", Destino = "Cañas", FechaCreacion = fechaCreacion, FechaEntrega = fechaCreacion.AddHours(1),
                        Monto = 5400.75m, TiempoTrasladoMinutos = 65.5 },
            },
        });

        MensajeSede copia = SerializadorMensajes.Deserializar(SerializadorMensajes.Serializar(original));

        Assert.Equal(TipoMensaje.ActualizacionEstadisticas, copia.Tipo);
        Assert.True(copia.EsDifusion);
        Assert.Equal("ALA", copia.SedeOrigen);
        Assert.Equal(original.Timestamp, copia.Timestamp);
        ActualizacionEstadisticasCarga carga = copia.ObtenerCarga<ActualizacionEstadisticasCarga>();
        Assert.Equal(2, carga.IngresosPorProducto.Length);
        Assert.Equal(("P001", "Arroz 1 kg", 4, 5400.75m),
            (carga.IngresosPorProducto[0]!.CodigoProducto, carga.IngresosPorProducto[0]!.NombreProducto,
             carga.IngresosPorProducto[0]!.UnidadesVendidas, carga.IngresosPorProducto[0]!.Ingresos));
        PedidoEntregadoPublicadoCarga pedido = Assert.Single(carga.PedidosEntregados)!;
        Assert.Equal(("ALA-0001", "Cañas", 5400.75m, 65.5), (pedido.IdPedido, pedido.Destino, pedido.Monto, pedido.TiempoTrasladoMinutos));
        Assert.Equal(fechaCreacion, pedido.FechaCreacion);
        Assert.Equal(fechaCreacion.AddHours(1), pedido.FechaEntrega);
    }

    [Fact]
    public void ActualizacionEstadisticas_Dirigida_ConservaElDestino()
    {
        MensajeSede original = MensajeSede.Crear("ALA", "SJO", new ActualizacionEstadisticasCarga());

        MensajeSede copia = SerializadorMensajes.Deserializar(SerializadorMensajes.Serializar(original));

        Assert.Equal("SJO", copia.SedeDestino);
        ActualizacionEstadisticasCarga carga = copia.ObtenerCarga<ActualizacionEstadisticasCarga>();
        Assert.Empty(carga.IngresosPorProducto);
        Assert.Empty(carga.PedidosEntregados);
    }

    [Fact]
    public void ActualizacionEstadisticas_ElTipoViajaComoTexto()
    {
        string json = Encoding.UTF8.GetString(SerializadorMensajes.Serializar(
            MensajeSede.Crear("ALA", null, new ActualizacionEstadisticasCarga())));

        Assert.Contains("\"tipo\":\"ActualizacionEstadisticas\"", json);
    }

    [Fact]
    public void ActualizacionEstadisticas_ConCamposFaltantesONulos_SeDeserializaParaValidarDespues()
    {
        byte[] cuerpo = Encoding.UTF8.GetBytes("""
            {"tipo":"ActualizacionEstadisticas","idMensaje":"1","sedeOrigen":"ALA","timestamp":"2026-03-01T10:00:00Z",
             "payload":{"ingresosPorProducto":[null,{"codigoProducto":"P001"}],"pedidosEntregados":[{}]}}
            """);

        ActualizacionEstadisticasCarga carga = SerializadorMensajes.Deserializar(cuerpo).ObtenerCarga<ActualizacionEstadisticasCarga>();

        Assert.Equal(2, carga.IngresosPorProducto.Length);
        Assert.Null(carga.IngresosPorProducto[0]);
        Assert.Null(carga.PedidosEntregados[0]!.IdPedido);
    }

    [Theory]
    [InlineData("""{"tipo":"ActualizacionEstadisticas","idMensaje":"1","sedeOrigen":"ALA","payload":{"ingresosPorProducto":"no es arreglo"}}""")]
    [InlineData("""{"tipo":"ActualizacionEstadisticas","idMensaje":"1","sedeOrigen":"ALA","payload":{"pedidosEntregados":[{"monto":"mucho"}]}}""")]
    [InlineData("""{"tipo":"ActualizacionEstadisticas","idMensaje":"1","sedeOrigen":"ALA","payload":[]}""")]
    public void ActualizacionEstadisticas_MalFormada_LanzaMensajeMalFormado(string contenido)
    {
        Assert.Throws<MensajeMalFormadoException>(() => SerializadorMensajes.Deserializar(Encoding.UTF8.GetBytes(contenido)));
    }
}

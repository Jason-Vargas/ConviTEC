using System;
using System.IO;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Persistence;

namespace ConviTEC.Tests.Persistence;

public sealed class RepositorioSedeJsonTests : IDisposable
{
    private static readonly DateTime Fecha = new(2026, 11, 7, 9, 30, 15, 123);
    private static readonly Producto Arroz = new("P001", "Arroz 1 kg", "Grano entero", "Granos", 1350m);
    private static readonly Producto Cafe = new("P003", "Café", "Tueste oscuro", "Abarrotes", 3200m);

    private readonly EntornoPruebasPersistencia _entorno = new();

    public void Dispose() => _entorno.Dispose();

    // =====================================================================
    // Inicialización desde la semilla
    // =====================================================================

    [Fact]
    public void SinArchivos_InicializaDesdeSemillaYCreaLosCuatroArchivos()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio("SJO");

        Assert.Empty(repositorio.ObtenerAdvertenciasCarga());
        ItemInventario[] inventario = repositorio.ObtenerInventario();
        Assert.Equal(3, inventario.Length);
        Assert.Equal("P001", inventario[0].CodigoProducto);
        Assert.Equal(10, inventario[0].Cantidad);
        Assert.Equal("Arroz 1 kg", inventario[0].Producto.Nombre);
        Assert.Equal(1600.50m, inventario[1].Producto.Precio);
        Assert.Equal(0, inventario[2].Cantidad); // P003 agotado pero registrado.
        Assert.False(repositorio.IntentarObtenerItem("P004", out _)); // P004 solo existe en LIM.
        Assert.Empty(repositorio.ObtenerPedidos());
        Assert.Empty(repositorio.ObtenerVentas());
        Assert.Empty(repositorio.ObtenerInventariosRemotos());

        foreach (string archivo in new[]
                 {
                     RepositorioSedeJson.NombreArchivoInventario, RepositorioSedeJson.NombreArchivoPedidos,
                     RepositorioSedeJson.NombreArchivoVentas, RepositorioSedeJson.NombreArchivoInventarioGlobal,
                 })
        {
            Assert.True(File.Exists(_entorno.RutaArchivo("SJO", archivo)), $"No se creó {archivo}");
        }
    }

    [Fact]
    public void CodigoSede_SeNormalizaAMayusculas()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio(" sjo ");

        Assert.Equal("SJO", repositorio.CodigoSede);
        Assert.Equal(Path.Combine(_entorno.Raiz, "SJO"), repositorio.DirectorioSede);
        Assert.Equal(3, repositorio.ObtenerInventario().Length);
    }

    [Fact]
    public void SedeSinInventarioSemilla_IniciaVacioConAdvertencia()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio("ALA");

        Assert.Empty(repositorio.ObtenerInventario());
        Assert.Single(repositorio.ObtenerAdvertenciasCarga());
        Assert.Contains("ALA", repositorio.ObtenerAdvertenciasCarga()[0]);
    }

    [Fact]
    public void SinCatalogoSemilla_InventarioVacioConAdvertencia()
    {
        File.Delete(Path.Combine(_entorno.DirectorioSemilla, "catalogo.json"));

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio("SJO");

        Assert.Empty(repositorio.ObtenerInventario());
        Assert.NotEmpty(repositorio.ObtenerAdvertenciasCarga());
    }

    [Fact]
    public void SemillaConRegistrosInvalidos_SeOmitenSoloEsosConAdvertencias()
    {
        _entorno.EscribirSemilla(Path.Combine("inventarios", "inventario-SJO.json"), """
            { "sede": "SJO", "existencias": [
                { "codigoProducto": "P001", "cantidad": 10 },
                { "codigoProducto": "P999", "cantidad": 3 },
                { "codigoProducto": "p001", "cantidad": 4 },
                { "codigoProducto": "P002", "cantidad": -2 },
                { "codigoProducto": "", "cantidad": 1 },
                null ] }
            """);

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio("SJO");

        ItemInventario[] inventario = repositorio.ObtenerInventario();
        Assert.Single(inventario);
        Assert.Equal(10, inventario[0].Cantidad);
        Assert.Equal(5, repositorio.ObtenerAdvertenciasCarga().Length);
    }

    [Fact]
    public void CatalogoSemillaCorrupto_NoSeCaeYAdvierte()
    {
        _entorno.EscribirSemilla("catalogo.json", "{ esto no es json ");

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio("SJO");

        Assert.Empty(repositorio.ObtenerInventario());
        Assert.NotEmpty(repositorio.ObtenerAdvertenciasCarga());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../otra")]
    [InlineData("SJ O")]
    [InlineData("seed")]
    [InlineData("C:")]
    public void CodigoSedeInvalido_Lanza(string codigo)
    {
        Assert.Throws<ArgumentException>(() => _entorno.CrearRepositorio(codigo));
    }

    // =====================================================================
    // Guardar y reiniciar: todo se reconstruye igual
    // =====================================================================

    [Fact]
    public void Inventario_GuardarYReiniciar_ReconstruyeIgual()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        ItemInventario arroz = repositorio.ObtenerItem("P001");
        arroz.Reservar(4);
        arroz.AgregarExistencias(5);
        repositorio.GuardarItem(arroz);
        repositorio.GuardarItem(new ItemInventario(new Producto("P050", "Nuevo", "Agregado en prueba", "Varios", 99.99m), 3, 1));
        Assert.True(repositorio.EliminarItem("P002"));

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();

        Assert.Empty(reiniciado.ObtenerAdvertenciasCarga());
        ItemInventario[] items = reiniciado.ObtenerInventario();
        Assert.Equal(3, items.Length);
        ItemInventario arrozCargado = reiniciado.ObtenerItem("p001");
        Assert.Equal(15, arrozCargado.Cantidad);
        Assert.Equal(4, arrozCargado.CantidadReservada);
        Assert.Equal(11, arrozCargado.Disponible);
        Assert.Equal("Grano entero", arrozCargado.Producto.Descripcion);
        ItemInventario nuevo = reiniciado.ObtenerItem("P050");
        Assert.Equal(99.99m, nuevo.Producto.Precio);
        Assert.Equal(1, nuevo.CantidadReservada);
        Assert.False(reiniciado.IntentarObtenerItem("P002", out _));
    }

    [Fact]
    public void GuardarItems_VariosConUnaSolaOperacion()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        ItemInventario arroz = repositorio.ObtenerItem("P001");
        ItemInventario frijoles = repositorio.ObtenerItem("P002");
        arroz.Reservar(2);
        frijoles.Reservar(5);
        repositorio.GuardarItems(new[] { arroz, frijoles });

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();

        Assert.Equal(2, reiniciado.ObtenerItem("P001").CantidadReservada);
        Assert.Equal(0, reiniciado.ObtenerItem("P002").Disponible);
    }

    [Fact]
    public void Inventario_OperacionesSobreInexistentes()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Throws<ElementoNoEncontradoException>(() => repositorio.ObtenerItem("P999"));
        Assert.False(repositorio.EliminarItem("P999"));
        Assert.Throws<ArgumentNullException>(() => repositorio.GuardarItem(null!));
        Assert.Throws<ArgumentException>(() => repositorio.GuardarItems(new ItemInventario[] { null! }));
        Assert.Throws<ArgumentException>(() => repositorio.ObtenerItem(" "));
    }

    [Fact]
    public void Pedidos_TodosLosEstados_GuardarYReiniciar_ReconstruyeIgual()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        var reservando = new Pedido(repositorio.GenerarIdPedido(), Fecha, "SJO", "Cartago");
        reservando.AgregarLinea(new LineaPedido("P001", 2, 1350m, "SJO"));
        repositorio.AgregarPedido(reservando);

        var pendiente = new Pedido(repositorio.GenerarIdPedido(), Fecha, "SJO", "Heredia");
        pendiente.AgregarLinea(new LineaPedido("P001", 6, 1350m, "SJO"));
        pendiente.AgregarLinea(new LineaPedido("P001", 4, 1350m, "ALA")); // Línea partida.
        pendiente.AgregarLinea(new LineaPedido("P004", 1, 1800m, "LIM"));
        pendiente.Confirmar();
        repositorio.AgregarPedido(pendiente);

        var entregado = new Pedido(repositorio.GenerarIdPedido(), Fecha, "SJO", "Limón");
        entregado.AgregarLinea(new LineaPedido("P003", 1, 3200m, "SJO"));
        entregado.Confirmar();
        entregado.MarcarEntregado(187.25, Fecha.AddHours(4));
        repositorio.AgregarPedido(entregado);

        var cancelado = new Pedido(repositorio.GenerarIdPedido(), Fecha, "SJO", "Liberia");
        cancelado.Cancelar("Sin existencias suficientes en ninguna sede");
        repositorio.AgregarPedido(cancelado);

        // Pedido recibido de otra sede en el que SJO participa.
        var deOtraSede = new Pedido("LIM-0042", Fecha, "LIM", "Siquirres");
        deOtraSede.AgregarLinea(new LineaPedido("P002", 3, 1600.50m, "SJO"));
        repositorio.AgregarPedido(deOtraSede);

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();

        Assert.Empty(reiniciado.ObtenerAdvertenciasCarga());
        Pedido[] pedidos = reiniciado.ObtenerPedidos();
        Assert.Equal(5, pedidos.Length);
        Assert.Equal("LIM-0042", pedidos[0].Id); // Ordenados por Id.

        AfirmarPedidosIguales(reservando, reiniciado.ObtenerPedido("SJO-0001"));
        AfirmarPedidosIguales(pendiente, reiniciado.ObtenerPedido("SJO-0002"));
        AfirmarPedidosIguales(entregado, reiniciado.ObtenerPedido("SJO-0003"));
        AfirmarPedidosIguales(cancelado, reiniciado.ObtenerPedido("sjo-0004"));
        AfirmarPedidosIguales(deOtraSede, reiniciado.ObtenerPedido("LIM-0042"));
        Assert.Equal(new[] { "SJO", "ALA", "LIM" }, reiniciado.ObtenerPedido("SJO-0002").ObtenerSedesParticipantes());
    }

    [Fact]
    public void ActualizarPedido_CambioDeEstadoPersiste()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        var pedido = new Pedido(repositorio.GenerarIdPedido(), Fecha, "SJO", "Cartago");
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1350m, "SJO"));
        repositorio.AgregarPedido(pedido);

        pedido.Confirmar();
        repositorio.ActualizarPedido(pedido);

        Assert.Equal(EstadoPedido.PendienteEntrega, _entorno.CrearRepositorio().ObtenerPedido(pedido.Id).Estado);
    }

    [Fact]
    public void GenerarIdPedido_ConsecutivoContinuaTrasReiniciar()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        Assert.Equal("SJO-0001", repositorio.GenerarIdPedido());
        Assert.Equal("SJO-0002", repositorio.GenerarIdPedido());

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();

        Assert.Equal("SJO-0003", reiniciado.GenerarIdPedido());
    }

    [Fact]
    public void AgregarPedidoConIdPropioMayor_AvanzaElConsecutivo()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.AgregarPedido(new Pedido("SJO-0010", Fecha, "SJO", "Cartago"));

        Assert.Equal("SJO-0011", repositorio.GenerarIdPedido());
    }

    [Fact]
    public void ContadorDesactualizadoEnArchivo_NoRepiteIdsExistentes()
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoPedidos, """
            { "sede": "SJO", "ultimoConsecutivo": 1, "pedidos": [
              { "id": "SJO-0007", "fechaCreacion": "2026-11-07T10:00:00", "estado": "Reservando",
                "sedeReceptora": "SJO", "destinoEntrega": "Cartago", "detalle": [] } ] }
            """);

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Equal("SJO-0008", repositorio.GenerarIdPedido());
    }

    [Fact]
    public void Pedidos_DuplicadosEInexistentes()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.AgregarPedido(new Pedido("SJO-0001", Fecha, "SJO", "Cartago"));

        Assert.Throws<ClaveDuplicadaException>(() => repositorio.AgregarPedido(new Pedido("sjo-0001", Fecha, "SJO", "Otro")));
        Assert.Throws<ElementoNoEncontradoException>(() => repositorio.ActualizarPedido(new Pedido("SJO-0099", Fecha, "SJO", "X")));
        Assert.Throws<ElementoNoEncontradoException>(() => repositorio.ObtenerPedido("SJO-0099"));
        Assert.False(repositorio.IntentarObtenerPedido("SJO-0099", out _));
        Assert.Single(_entorno.CrearRepositorio().ObtenerPedidos());
    }

    [Fact]
    public void Ventas_GuardarYReiniciar_ReconstruyeIgualYEnOrden()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        var primera = new Venta("SJO-0001", "SJO", Fecha, new[]
        {
            new LineaVenta("P001", "Arroz 1 kg", 2, 1350m),
            new LineaVenta("P002", "Frijoles", 1, 1600.50m),
        });
        var segunda = new Venta("SJO-0002", "SJO", Fecha.AddDays(1), new[] { new LineaVenta("P003", "Café", 3, 3200m) });
        repositorio.RegistrarVenta(primera);
        repositorio.RegistrarVenta(segunda);

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();

        Venta[] ventas = reiniciado.ObtenerVentas();
        Assert.Equal(2, ventas.Length);
        Assert.Equal("SJO-0001", ventas[0].IdPedido);
        Assert.Equal(Fecha, ventas[0].Fecha);
        Assert.Equal(4300.50m, ventas[0].MontoTotal);
        Assert.Equal(3, ventas[0].CantidadArticulos);
        Assert.Equal("Frijoles", ventas[0].ObtenerLineas()[1].NombreProducto);
        Assert.Equal(9600m, ventas[1].MontoTotal);
    }

    [Fact]
    public void Ventas_DelMismoPedido_SeRechazan()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.RegistrarVenta(new Venta("SJO-0001", "SJO", Fecha, new[] { new LineaVenta("P001", "Arroz", 1, 1m) }));

        Assert.Throws<ClaveDuplicadaException>(() =>
            repositorio.RegistrarVenta(new Venta("SJO-0001", "SJO", Fecha, new[] { new LineaVenta("P002", "X", 1, 1m) })));
        Assert.Single(repositorio.ObtenerVentas());
    }

    [Fact]
    public void InventarioGlobal_GuardarReemplazarYReiniciar()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.ActualizarInventarioRemoto(new InventarioRemoto("LIM", Fecha,
            new[] { new ExistenciaRemota(Arroz, 9), new ExistenciaRemota(Cafe, 0) }));
        repositorio.ActualizarInventarioRemoto(new InventarioRemoto("ALA", Fecha, new[] { new ExistenciaRemota(Arroz, 50) }));
        repositorio.ActualizarInventarioRemoto(new InventarioRemoto("LIM", Fecha.AddMinutes(5),
            new[] { new ExistenciaRemota(Arroz, 7) })); // Reemplaza la instantánea anterior de LIM.

        RepositorioSedeJson reiniciado = _entorno.CrearRepositorio();

        InventarioRemoto[] remotos = reiniciado.ObtenerInventariosRemotos();
        Assert.Equal(2, remotos.Length);
        Assert.Equal("ALA", remotos[0].CodigoSede);
        Assert.True(reiniciado.IntentarObtenerInventarioRemoto("lim", out InventarioRemoto? limon));
        Assert.Equal(Fecha.AddMinutes(5), limon.FechaActualizacion);
        Assert.Equal(7, limon.DisponibleDe("P001"));
        Assert.Equal(0, limon.DisponibleDe("P003"));
        Assert.Equal("Arroz 1 kg", limon.ObtenerExistencias()[0].Producto.Nombre);
        Assert.False(reiniciado.IntentarObtenerInventarioRemoto("LIB", out _));
    }

    [Fact]
    public void InventarioGlobal_PropiaSede_SeRechaza()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Throws<ArgumentException>(() =>
            repositorio.ActualizarInventarioRemoto(new InventarioRemoto("SJO", Fecha, Array.Empty<ExistenciaRemota>())));
    }

    [Fact]
    public void Guardar_NoDejaArchivosTemporales()
    {
        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        repositorio.GuardarItem(repositorio.ObtenerItem("P001"));
        repositorio.GenerarIdPedido();
        repositorio.RegistrarVenta(new Venta("SJO-0001", "SJO", Fecha, new[] { new LineaVenta("P001", "Arroz", 1, 1m) }));

        Assert.Equal(0, _entorno.ContarArchivos("SJO", ".tmp"));
    }

    // =====================================================================
    // Archivos corruptos, vacíos o con registros inválidos
    // =====================================================================

    [Theory]
    [InlineData("{ \"sede\": \"SJO\", \"items\": [ { \"producto\": ")]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("null")]
    [InlineData("[1, 2, 3]")]
    [InlineData("texto cualquiera")]
    public void InventarioCorruptoOVacio_SeRespaldaYReinicializaDesdeSemilla(string contenido)
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoInventario, contenido);

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Equal(3, repositorio.ObtenerInventario().Length);
        Assert.Single(repositorio.ObtenerAdvertenciasCarga());
        Assert.Contains(RepositorioSedeJson.NombreArchivoInventario, repositorio.ObtenerAdvertenciasCarga()[0]);
        Assert.Equal(1, _entorno.ContarArchivos("SJO", ".corrupto-"));

        // El archivo reinicializado ya es válido: el siguiente arranque no repite la advertencia.
        Assert.Empty(_entorno.CrearRepositorio().ObtenerAdvertenciasCarga());
    }

    [Theory]
    [InlineData(RepositorioSedeJson.NombreArchivoPedidos)]
    [InlineData(RepositorioSedeJson.NombreArchivoVentas)]
    [InlineData(RepositorioSedeJson.NombreArchivoInventarioGlobal)]
    public void OtrosArchivosCorruptos_SeRespaldanEInicianVacios(string nombreArchivo)
    {
        _entorno.EscribirArchivoDeSede("SJO", nombreArchivo, "{{{ basura");

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Empty(repositorio.ObtenerPedidos());
        Assert.Empty(repositorio.ObtenerVentas());
        Assert.Empty(repositorio.ObtenerInventariosRemotos());
        Assert.Equal(3, repositorio.ObtenerInventario().Length);
        Assert.Single(repositorio.ObtenerAdvertenciasCarga());
        Assert.Equal(1, _entorno.ContarArchivos("SJO", ".corrupto-"));
        Assert.Equal("SJO-0001", repositorio.GenerarIdPedido());
    }

    [Fact]
    public void ArchivoVacioDeCeroBytes_NoSeCae()
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoPedidos, string.Empty);
        File.WriteAllBytes(_entorno.RutaArchivo("SJO", RepositorioSedeJson.NombreArchivoPedidos), Array.Empty<byte>());

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Empty(repositorio.ObtenerPedidos());
        Assert.Contains("vacío", repositorio.ObtenerAdvertenciasCarga()[0]);
    }

    [Fact]
    public void RegistrosInvalidosDentroDeArchivoValido_SeOmitenSoloEsosYSeConservaElOriginal()
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoInventario, """
            { "sede": "SJO", "items": [
              { "producto": { "codigo": "P001", "nombre": "Arroz", "categoria": "Granos", "precio": 1350 }, "cantidad": 8, "cantidadReservada": 2 },
              { "producto": { "codigo": "P002", "nombre": "Frijoles", "categoria": "Granos", "precio": 1600 }, "cantidad": -5 },
              { "producto": { "codigo": "P003", "nombre": "Café", "categoria": "Abarrotes", "precio": 3200 }, "cantidad": 1, "cantidadReservada": 9 },
              { "producto": null, "cantidad": 1 },
              { "producto": { "codigo": "P001", "nombre": "Repetido", "categoria": "Granos", "precio": 1 }, "cantidad": 1 },
              null
            ] }
            """);
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoPedidos, """
            { "sede": "SJO", "ultimoConsecutivo": 2, "pedidos": [
              { "id": "SJO-0001", "fechaCreacion": "2026-11-07T10:00:00", "estado": "Reservando", "sedeReceptora": "SJO", "destinoEntrega": "Cartago" },
              { "id": "SJO-0002", "fechaCreacion": "2026-11-07T10:00:00", "estado": "Inventado", "sedeReceptora": "SJO", "destinoEntrega": "Cartago" },
              { "id": "SJO-0003", "fechaCreacion": "2026-11-07T10:00:00", "estado": "Entregado", "sedeReceptora": "SJO", "destinoEntrega": "Cartago",
                "detalle": [ { "codigoProducto": "P001", "cantidad": 1, "precioUnitario": 10, "sedeOrigen": "SJO" } ] },
              { "id": "SJO-0004", "fechaCreacion": "2026-11-07T10:00:00", "estado": "PendienteEntrega", "sedeReceptora": "SJO", "destinoEntrega": "Cartago", "detalle": [] },
              { "id": "SJO-0005", "fechaCreacion": "2026-11-07T10:00:00", "estado": "cancelado", "sedeReceptora": "SJO", "destinoEntrega": "Cartago" }
            ] }
            """);

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        // Inventario: solo el primer ítem es válido (cantidad negativa, reservada > cantidad, sin producto, repetido, nulo).
        ItemInventario[] items = repositorio.ObtenerInventario();
        Assert.Single(items);
        Assert.Equal(2, items[0].CantidadReservada);

        // Pedidos: se omiten estado desconocido, entregado sin fecha y pendiente sin líneas.
        Pedido[] pedidos = repositorio.ObtenerPedidos();
        Assert.Equal(2, pedidos.Length);
        Assert.Equal("SJO-0001", pedidos[0].Id);
        Assert.Equal(EstadoPedido.Cancelado, pedidos[1].Estado); // Estado sin distinguir mayúsculas.
        Assert.Equal("(motivo no registrado)", pedidos[1].MotivoRechazo);

        // 5 ítems + 3 pedidos omitidos, más 2 avisos de copia del original.
        Assert.Equal(10, repositorio.ObtenerAdvertenciasCarga().Length);
        Assert.Equal(2, _entorno.ContarArchivos("SJO", ".omitidos-"));

        // El consecutivo respeta el mayor Id visto en el archivo.
        Assert.Equal("SJO-0006", repositorio.GenerarIdPedido());
    }

    [Fact]
    public void ArchivoDeOtraSede_SeCargaConAdvertencia()
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoVentas, """{ "sede": "LIM", "ventas": [] }""");

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Single(repositorio.ObtenerAdvertenciasCarga());
        Assert.Contains("LIM", repositorio.ObtenerAdvertenciasCarga()[0]);
    }

    [Fact]
    public void InventarioGlobalConLaPropiaSede_SeOmite()
    {
        _entorno.EscribirArchivoDeSede("SJO", RepositorioSedeJson.NombreArchivoInventarioGlobal, """
            { "sede": "SJO", "inventarios": [
              { "codigoSede": "SJO", "fechaActualizacion": "2026-11-07T10:00:00", "existencias": [] },
              { "codigoSede": "LIM", "fechaActualizacion": "2026-11-07T10:00:00", "existencias": [] } ] }
            """);

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();

        Assert.Single(repositorio.ObtenerInventariosRemotos());
        Assert.Equal("LIM", repositorio.ObtenerInventariosRemotos()[0].CodigoSede);
    }

    [Fact]
    public void FalloAlEscribir_LanzaErrorPersistenciaYRevierteElCambioEnMemoria()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // El bloqueo exclusivo de archivos solo es obligatorio en Windows.
        }

        RepositorioSedeJson repositorio = _entorno.CrearRepositorio();
        string rutaInventario = _entorno.RutaArchivo("SJO", RepositorioSedeJson.NombreArchivoInventario);
        var nuevo = new ItemInventario(new Producto("P077", "Nuevo", null, "Varios", 1m), 1);

        using (new FileStream(rutaInventario, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<ErrorPersistenciaException>(() => repositorio.GuardarItem(nuevo));
            Assert.Throws<ErrorPersistenciaException>(() => repositorio.EliminarItem("P001"));
        }

        Assert.False(repositorio.IntentarObtenerItem("P077", out _));
        Assert.True(repositorio.IntentarObtenerItem("P001", out _));
        Assert.Equal(0, _entorno.ContarArchivos("SJO", ".tmp"));
        Assert.Equal(3, _entorno.CrearRepositorio().ObtenerInventario().Length);
    }

    // =====================================================================
    // Utilidades
    // =====================================================================

    private static void AfirmarPedidosIguales(Pedido esperado, Pedido real)
    {
        Assert.Equal(esperado.Id, real.Id);
        Assert.Equal(esperado.FechaCreacion, real.FechaCreacion);
        Assert.Equal(esperado.Estado, real.Estado);
        Assert.Equal(esperado.SedeReceptora, real.SedeReceptora);
        Assert.Equal(esperado.DestinoEntrega, real.DestinoEntrega);
        Assert.Equal(esperado.MotivoRechazo, real.MotivoRechazo);
        Assert.Equal(esperado.TiempoTrasladoMinutos, real.TiempoTrasladoMinutos);
        Assert.Equal(esperado.FechaEntrega, real.FechaEntrega);
        Assert.Equal(esperado.MontoTotal, real.MontoTotal);
        Assert.Equal(esperado.ObtenerSedesParticipantes(), real.ObtenerSedesParticipantes());

        LineaPedido[] lineasEsperadas = esperado.ObtenerDetalle();
        LineaPedido[] lineasReales = real.ObtenerDetalle();
        Assert.Equal(lineasEsperadas.Length, lineasReales.Length);
        for (int i = 0; i < lineasEsperadas.Length; i++)
        {
            Assert.Equal(lineasEsperadas[i].CodigoProducto, lineasReales[i].CodigoProducto);
            Assert.Equal(lineasEsperadas[i].Cantidad, lineasReales[i].Cantidad);
            Assert.Equal(lineasEsperadas[i].PrecioUnitario, lineasReales[i].PrecioUnitario);
            Assert.Equal(lineasEsperadas[i].SedeOrigen, lineasReales[i].SedeOrigen);
        }
    }
}

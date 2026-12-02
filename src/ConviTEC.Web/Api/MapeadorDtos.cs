using System;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Inventario;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Sedes;
using ConviTEC.Domain.Ventas;
using ConviTEC.Web.Api.Dtos;

namespace ConviTEC.Web.Api;

/// <summary>
/// Conversión de objetos de dominio/servicios a DTOs de la API (solo arreglos <c>T[]</c>, sin colecciones nativas).
/// Es la única clase que conoce ambos lados; los endpoints solo llaman servicios y este mapeador.
/// </summary>
public static class MapeadorDtos
{
    /// <summary>Índice código de producto → nombre, a partir del catálogo global (para mostrar nombres en los pedidos).</summary>
    public static ArbolAVL<string, string> IndiceNombres(DisponibilidadProducto[] catalogo)
    {
        var nombres = new ArbolAVL<string, string>();
        foreach (DisponibilidadProducto producto in catalogo)
        {
            nombres.InsertarOActualizar(producto.Producto.Codigo, producto.Producto.Nombre);
        }
        return nombres;
    }

    public static SedeDto Sede(Sede sede) => new(sede.Codigo, sede.Nombre, sede.UbicacionNodo);

    public static ItemInventarioDto Item(ItemInventario item) => new(item.CodigoProducto, item.Producto.Nombre,
        item.Producto.Descripcion, item.Producto.Categoria, item.Producto.Precio, item.Cantidad, item.CantidadReservada, item.Disponible);

    public static ItemInventarioDto[] Items(ItemInventario[] items) => Convertir(items, Item);

    public static ProductoGlobalDto ProductoGlobal(DisponibilidadProducto producto)
    {
        DisponibilidadSedeDto[] porSede = Convertir(producto.ObtenerPorSede(), d =>
            new DisponibilidadSedeDto(d.CodigoSede, d.NombreSede, d.Disponible, d.EsLocal, d.TieneDatos, d.FechaActualizacion));
        return new ProductoGlobalDto(producto.Producto.Codigo, producto.Producto.Nombre, producto.Producto.Categoria,
            producto.Producto.Precio, producto.TotalDisponible, porSede);
    }

    public static PedidoDto Pedido(Pedido pedido, ArbolAVL<string, string> nombres)
    {
        LineaPedidoDto[] lineas = Convertir(pedido.ObtenerDetalle(), l => new LineaPedidoDto(l.CodigoProducto,
            Nombre(nombres, l.CodigoProducto), l.Cantidad, l.PrecioUnitario, l.Subtotal, l.SedeOrigen));
        return new PedidoDto(pedido.Id, pedido.FechaCreacion, pedido.Estado, pedido.SedeReceptora, pedido.DestinoEntrega,
            pedido.MontoTotal, pedido.ObtenerSedesParticipantes(), lineas, pedido.MotivoRechazo, pedido.TiempoTrasladoMinutos,
            pedido.FechaEntrega);
    }

    public static PedidoDto[] Pedidos(Pedido[] pedidos, ArbolAVL<string, string> nombres) =>
        Convertir(pedidos, p => Pedido(p, nombres));

    public static ParadaDto Parada(ParadaEntrega parada, ArbolAVL<string, string> nombres) => new(parada.Numero,
        parada.Origen, parada.Destino, parada.TiempoTramoMinutos, parada.TiempoAcumuladoMinutos, parada.ObtenerCamino(),
        Pedidos(parada.ObtenerPedidos(), nombres));

    public static ParadaDto[] Paradas(ParadaEntrega[] paradas, ArbolAVL<string, string> nombres) =>
        Convertir(paradas, p => Parada(p, nombres));

    public static NoEntregableDto[] NoEntregables(PedidoNoEntregable[] pedidos) => Convertir(pedidos, p =>
        new NoEntregableDto(p.Pedido.Id, p.Pedido.DestinoEntrega, p.Motivo.ToString(), p.Detalle));

    public static VentaDto Venta(Venta venta)
    {
        LineaVentaDto[] lineas = Convertir(venta.ObtenerLineas(), l =>
            new LineaVentaDto(l.CodigoProducto, l.NombreProducto, l.Cantidad, l.PrecioUnitario, l.Subtotal));
        return new VentaDto(venta.IdPedido, venta.CodigoSede, venta.Fecha, venta.MontoTotal, venta.CantidadArticulos, lineas);
    }

    public static VentaDto[] Ventas(Venta[] ventas) => Convertir(ventas, Venta);

    public static IngresoProductoDto Ingreso(IngresoProducto ingreso) =>
        new(ingreso.CodigoProducto, ingreso.NombreProducto, ingreso.UnidadesVendidas, ingreso.Ingresos);

    public static IngresoProductoDto[] Ingresos(IngresoProducto[] ingresos) => Convertir(ingresos, Ingreso);

    /// <summary>El rendimiento se redondea a 2 decimales (céntimos por minuto) para mostrarlo.</summary>
    public static RendimientoPedidoDto Rendimiento(RendimientoPedido rendimiento) => new(rendimiento.IdPedido,
        rendimiento.Pedido.DestinoEntrega, rendimiento.Pedido.FechaEntrega, rendimiento.Monto, rendimiento.TiempoTrasladoMinutos,
        rendimiento.ColonesPorMinuto is decimal valor ? decimal.Round(valor, 2) : null, rendimiento.SinTraslado);

    public static RendimientoPedidoDto[] Rendimientos(RendimientoPedido[] rendimientos) => Convertir(rendimientos, Rendimiento);

    // ----- Estadísticas globales -----

    public static CoberturaSedeDto[] Cobertura(CoberturaSede[] cobertura) => Convertir(cobertura, c =>
        new CoberturaSedeDto(c.CodigoSede, c.NombreSede, c.EsLocal, c.TieneDatos, c.FechaActualizacion));

    /// <summary>"Sin datos de: LIB, LIM" si falta alguna sede; cadena vacía si hay datos de todas.</summary>
    public static string NotaCobertura(CoberturaSede[] cobertura)
    {
        var faltantes = new ListaEnlazada<string>();
        foreach (CoberturaSede sede in cobertura)
        {
            if (!sede.TieneDatos)
            {
                faltantes.AgregarAlFinal(sede.CodigoSede);
            }
        }
        return faltantes.Conteo == 0 ? string.Empty : $"Sin datos de: {string.Join(", ", faltantes.ToArray())}";
    }

    public static IngresoProductoGlobalDto IngresoGlobal(IngresoProductoGlobal ingreso) => new(ingreso.CodigoProducto,
        ingreso.NombreProducto, ingreso.UnidadesVendidas, ingreso.Ingresos,
        Convertir(ingreso.ObtenerAportes(), a => new AporteSedeDto(a.CodigoSede, a.UnidadesVendidas, a.Ingresos)));

    public static IngresoProductoGlobalDto[] IngresosGlobales(IngresoProductoGlobal[] ingresos) => Convertir(ingresos, IngresoGlobal);

    /// <summary>El rendimiento se redondea a 2 decimales (céntimos por minuto) para mostrarlo.</summary>
    public static RendimientoPedidoGlobalDto RendimientoGlobal(RendimientoPedidoGlobal rendimiento) => new(rendimiento.CodigoSede,
        rendimiento.IdPedido, rendimiento.Pedido.Destino, rendimiento.Pedido.FechaEntrega, rendimiento.Monto,
        rendimiento.TiempoTrasladoMinutos, rendimiento.ColonesPorMinuto is decimal valor ? decimal.Round(valor, 2) : null,
        rendimiento.SinTraslado);

    public static RendimientoPedidoGlobalDto[] RendimientosGlobales(RendimientoPedidoGlobal[] rendimientos) =>
        Convertir(rendimientos, RendimientoGlobal);

    /// <summary>Convierte un arreglo elemento por elemento (reemplazo propio de Select/ToArray).</summary>
    public static TDestino[] Convertir<TOrigen, TDestino>(TOrigen[] origen, Func<TOrigen, TDestino> convertir)
    {
        var destino = new TDestino[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            destino[i] = convertir(origen[i]);
        }
        return destino;
    }

    private static string Nombre(ArbolAVL<string, string> nombres, string codigo) =>
        nombres.IntentarBuscar(codigo, out string? nombre) ? nombre : codigo;
}

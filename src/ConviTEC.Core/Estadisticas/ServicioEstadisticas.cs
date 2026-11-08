using System;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.DataStructures.Ordenamiento;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Consultas y estadísticas de la sede. Solo lee del repositorio; no modifica nada.
/// Usa únicamente estructuras propias (<see cref="ArbolAVL{TClave,TValor}"/>, <see cref="ListaEnlazada{T}"/>) y
/// <see cref="MergeSort"/>, que es estable.
/// <list type="bullet">
/// <item>Historial de ventas (una venta por pedido entregado) e historial de pedidos (todos los estados), ordenables por fecha.</item>
/// <item>Pedidos pendientes de entrega.</item>
/// <item>Ingresos por producto y producto estrella (AVL por código; empates y "sin ventas" explícitos).</item>
/// <item>Peores pedidos por rendimiento ₡/min de traslado (el tiempo 0 se trata aparte).</item>
/// <item>Ingresos totales.</item>
/// </list>
/// Las ventas salen de <see cref="IRepositorioSede.ObtenerVentas"/> (solo están las de esta sede). Los pedidos se filtran
/// por <see cref="Pedido.SedeReceptora"/>, porque el repositorio también puede guardar pedidos de otras sedes en los
/// que esta participa, y esos no son suyos.
/// </summary>
public sealed class ServicioEstadisticas
{
    private readonly IRepositorioSede _repositorio;

    public ServicioEstadisticas(IRepositorioSede repositorio)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
    }

    public string CodigoSede => _repositorio.CodigoSede;

    // =====================================================================
    // Historiales
    // =====================================================================

    /// <summary>
    /// Ventas de la sede (cada una con sus productos, cantidades, precios unitarios, subtotales y monto total)
    /// ordenadas por fecha de venta (= fecha de entrega). En la misma fecha decide el Id del pedido.
    /// Por defecto, las más recientes primero. Sin ventas → arreglo vacío.
    /// </summary>
    public Venta[] ObtenerHistorialVentas(OrdenFecha orden = OrdenFecha.Descendente)
    {
        Venta[] ventas = _repositorio.ObtenerVentas();
        Comparacion<Venta> porFecha = Comparadores.Luego(
            Comparadores.PorClave<Venta, DateTime>(v => v.Fecha),
            (x, y) => string.CompareOrdinal(x.IdPedido, y.IdPedido));
        MergeSort.Ordenar(ventas, AplicarSentido(porFecha, orden));
        return ventas;
    }

    /// <summary>
    /// Pedidos recibidos por la sede, en cualquier estado (o solo en <paramref name="estado"/> si se indica),
    /// ordenados por fecha de creación; en la misma fecha decide el Id. Por defecto, los más recientes primero.
    /// </summary>
    public Pedido[] ObtenerHistorialPedidos(EstadoPedido? estado = null, OrdenFecha orden = OrdenFecha.Descendente)
    {
        var filtrados = new ListaEnlazada<Pedido>();
        foreach (Pedido pedido in _repositorio.ObtenerPedidos())
        {
            if (pedido.SedeReceptora == CodigoSede && (estado is null || pedido.Estado == estado.Value))
            {
                filtrados.AgregarAlFinal(pedido);
            }
        }

        Pedido[] pedidos = filtrados.ToArray();
        Comparacion<Pedido> porFecha = Comparadores.Luego(
            Comparadores.PorClave<Pedido, DateTime>(p => p.FechaCreacion),
            (x, y) => string.CompareOrdinal(x.Id, y.Id));
        MergeSort.Ordenar(pedidos, AplicarSentido(porFecha, orden));
        return pedidos;
    }

    /// <summary>Pedidos de la sede en PendienteEntrega, los más antiguos primero (los que más llevan esperando).</summary>
    public Pedido[] ObtenerPedidosPendientes() => ObtenerHistorialPedidos(EstadoPedido.PendienteEntrega, OrdenFecha.Ascendente);

    // =====================================================================
    // Ingresos
    // =====================================================================

    /// <summary>Suma de los montos de todas las ventas de la sede (₡). Sin ventas → 0.</summary>
    public decimal ObtenerIngresosTotales()
    {
        decimal total = 0m;
        foreach (Venta venta in _repositorio.ObtenerVentas())
        {
            total += venta.MontoTotal;
        }
        return total;
    }

    /// <summary>
    /// Ingresos y unidades vendidas de cada producto, de mayor a menor ingreso. Si dos productos ingresaron lo mismo,
    /// va primero el de menor código. Sin ventas → arreglo vacío.
    /// </summary>
    public IngresoProducto[] ObtenerIngresosPorProducto()
    {
        IngresoProducto[] productos = AcumularIngresosPorProducto();   // Ya vienen por código (in-orden del AVL).
        MergeSort.Ordenar(productos, Comparadores.Luego(
            Comparadores.Invertir(Comparadores.PorClave<IngresoProducto, decimal>(p => p.Ingresos)),
            (x, y) => string.CompareOrdinal(x.CodigoProducto, y.CodigoProducto)));
        return productos;
    }

    /// <summary>
    /// Producto estrella: el que más ingresos generó (unidades vendidas × precio unitario, sumando todas las ventas).
    /// <list type="number">
    /// <item>Se acumulan los ingresos en un AVL por código de producto: O(L log P), con L líneas de venta y P productos.</item>
    /// <item>Un recorrido in-orden busca el máximo y junta los empatados: O(P). Salen ordenados por código.</item>
    /// </list>
    /// Sin ventas → <see cref="ResultadoProductoEstrella.SinVentas"/>. Empate exacto → todos los empatados.
    /// </summary>
    public ResultadoProductoEstrella ObtenerProductoEstrella()
    {
        IngresoProducto[] productos = AcumularIngresosPorProducto();
        if (productos.Length == 0)
        {
            return ResultadoProductoEstrella.SinVentas();
        }

        decimal maximo = productos[0].Ingresos;
        var ganadores = new ListaEnlazada<IngresoProducto>();
        foreach (IngresoProducto producto in productos)
        {
            if (producto.Ingresos > maximo)
            {
                maximo = producto.Ingresos;
                ganadores.Limpiar();
                ganadores.AgregarAlFinal(producto);
            }
            else if (producto.Ingresos == maximo)
            {
                ganadores.AgregarAlFinal(producto);
            }
        }
        return ResultadoProductoEstrella.ConGanadores(ganadores.ToArray());
    }

    // =====================================================================
    // Rendimiento de entregas
    // =====================================================================

    /// <summary>
    /// Los <paramref name="cantidad"/> pedidos entregados de la sede con PEOR rendimiento, donde
    /// rendimiento = monto del pedido (₡) / tiempo de traslado (min). Se ordenan de menor a mayor con
    /// <see cref="MergeSort"/>; si empatan, va primero el más antiguo (fecha de creación y luego Id).
    /// <para>
    /// <b>Tiempo de traslado 0</b> (p. ej. la entrega es en la misma ubicación de la sede): el cociente no está definido.
    /// No se trata como infinito ni como cero, porque cualquiera de los dos inventaría un rendimiento. Esos pedidos quedan
    /// FUERA del ranking y se devuelven aparte en <see cref="ResultadoPeoresPedidos.ObtenerSinTraslado"/>.
    /// </para>
    /// Si hay menos pedidos que <paramref name="cantidad"/>, se devuelven todos. Sin entregas → resultado vacío.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Si <paramref name="cantidad"/> ≤ 0.</exception>
    public ResultadoPeoresPedidos ObtenerPeoresPedidos(int cantidad)
    {
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), cantidad, "La cantidad de pedidos a mostrar debe ser mayor que cero.");
        }

        var conTraslado = new ListaEnlazada<RendimientoPedido>();
        var sinTraslado = new ListaEnlazada<RendimientoPedido>();
        foreach (Pedido pedido in ObtenerHistorialPedidos(EstadoPedido.Entregado, OrdenFecha.Ascendente))
        {
            if (pedido.TiempoTrasladoMinutos is not double tiempo)
            {
                continue; // Un pedido Entregado siempre tiene tiempo (lo exige el dominio); defensa ante datos inesperados.
            }

            decimal monto = pedido.MontoTotal;
            if (tiempo == 0)
            {
                sinTraslado.AgregarAlFinal(new RendimientoPedido(pedido, monto, tiempo, null));
            }
            else
            {
                conTraslado.AgregarAlFinal(new RendimientoPedido(pedido, monto, tiempo, monto / (decimal)tiempo));
            }
        }

        RendimientoPedido[] ranking = conTraslado.ToArray();
        MergeSort.Ordenar(ranking, Comparadores.Luego(
            Comparadores.PorClave<RendimientoPedido, decimal>(r => r.ColonesPorMinuto!.Value),
            Comparadores.Luego(
                Comparadores.PorClave<RendimientoPedido, DateTime>(r => r.Pedido.FechaCreacion),
                (x, y) => string.CompareOrdinal(x.IdPedido, y.IdPedido))));

        int tomar = cantidad < ranking.Length ? cantidad : ranking.Length;
        var peores = new RendimientoPedido[tomar];
        for (int i = 0; i < tomar; i++)
        {
            peores[i] = ranking[i];
        }
        return new ResultadoPeoresPedidos(peores, sinTraslado.ToArray(), ranking.Length);
    }

    // =====================================================================
    // Auxiliares
    // =====================================================================

    /// <summary>Acumulador mutable por producto (valor del AVL); se actualiza en sitio, sin reinsertar.</summary>
    private sealed class Acumulado
    {
        public Acumulado(string nombre)
        {
            Nombre = nombre;
        }

        public string Nombre;
        public int Unidades;
        public decimal Ingresos;
    }

    /// <summary>
    /// Recorre todas las líneas de todas las ventas y acumula unidades e ingresos en un AVL por código de producto.
    /// Devuelve los productos ordenados por código (recorrido in-orden). El nombre es el de la última venta registrada
    /// que incluye el producto.
    /// </summary>
    private IngresoProducto[] AcumularIngresosPorProducto()
    {
        var porCodigo = new ArbolAVL<string, Acumulado>();
        foreach (Venta venta in _repositorio.ObtenerVentas())
        {
            foreach (LineaVenta linea in venta.ObtenerLineas())
            {
                if (!porCodigo.IntentarBuscar(linea.CodigoProducto, out Acumulado? acumulado))
                {
                    acumulado = new Acumulado(linea.NombreProducto);
                    porCodigo.Insertar(linea.CodigoProducto, acumulado);
                }
                acumulado.Nombre = linea.NombreProducto;
                acumulado.Unidades += linea.Cantidad;
                acumulado.Ingresos += linea.Subtotal;
            }
        }

        ParClaveValor<string, Acumulado>[] pares = porCodigo.RecorridoInOrden();
        var productos = new IngresoProducto[pares.Length];
        for (int i = 0; i < pares.Length; i++)
        {
            Acumulado datos = pares[i].Valor;
            productos[i] = new IngresoProducto(pares[i].Clave, datos.Nombre, datos.Unidades, datos.Ingresos);
        }
        return productos;
    }

    private static Comparacion<T> AplicarSentido<T>(Comparacion<T> ascendente, OrdenFecha orden) =>
        orden == OrdenFecha.Ascendente ? ascendente : Comparadores.Invertir(ascendente);
}

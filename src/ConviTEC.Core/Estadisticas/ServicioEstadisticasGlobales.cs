using System;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.DataStructures.Ordenamiento;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Sedes;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Estadísticas de TODA la cadena. Combina el resumen local (que calcula <see cref="ServicioEstadisticas"/>) con las copias
/// de las demás sedes que llegaron por mensajes (<see cref="IRepositorioEstadisticasGlobales"/>): esta sede nunca lee
/// archivos ni estructuras de otra. Solo lee; no modifica nada.
/// <list type="bullet">
/// <item>Ingresos por producto: AVL por código de producto que acumula a todas las sedes (con el desglose por sede) y
/// <see cref="MergeSort"/> para ordenar (mayor ingreso primero; empate por código).</item>
/// <item>Producto estrella global: los de mayor ingreso del ranking (empate → todos, por código; sin ventas → resultado explícito).</item>
/// <item>Peores pedidos: ₡/min de traslado de los pedidos entregados de todas las sedes, de menor a mayor; empate → más
/// antiguo, luego sede y luego Id. Tiempo 0 → fuera del ranking, listado aparte.</item>
/// <item>Cobertura: por cada sede del grafo, si hay datos y cuándo llegaron (para detectar una sede apagada).</item>
/// </list>
/// </summary>
public sealed class ServicioEstadisticasGlobales
{
    private readonly ServicioEstadisticas _local;
    private readonly IRepositorioEstadisticasGlobales _remotas;
    private readonly GrafoDistribucion _grafo;

    public ServicioEstadisticasGlobales(ServicioEstadisticas local, IRepositorioEstadisticasGlobales remotas, GrafoDistribucion grafo)
    {
        _local = local ?? throw new ArgumentNullException(nameof(local));
        _remotas = remotas ?? throw new ArgumentNullException(nameof(remotas));
        _grafo = grafo ?? throw new ArgumentNullException(nameof(grafo));
    }

    public string CodigoSede => _local.CodigoSede;

    // =====================================================================
    // Instantánea propia (es lo que se difunde a las demás sedes)
    // =====================================================================

    /// <summary>Estadísticas actuales de esta sede: ingresos por producto y pedidos entregados (con y sin traslado).</summary>
    public EstadisticasSede CrearInstantaneaLocal()
    {
        ResultadoPeoresPedidos rendimientos = _local.ObtenerPeoresPedidos(int.MaxValue);   // Todos, no solo los peores.
        var pedidos = new ListaEnlazada<PedidoEntregadoSede>();
        foreach (RendimientoPedido rendimiento in rendimientos.ObtenerPeores())
        {
            pedidos.AgregarAlFinal(Convertir(rendimiento));
        }
        foreach (RendimientoPedido rendimiento in rendimientos.ObtenerSinTraslado())
        {
            pedidos.AgregarAlFinal(Convertir(rendimiento));
        }
        return new EstadisticasSede(CodigoSede, DateTime.UtcNow, _local.ObtenerIngresosPorProducto(), pedidos.ToArray());
    }

    private static PedidoEntregadoSede Convertir(RendimientoPedido rendimiento)
    {
        Pedido pedido = rendimiento.Pedido;
        return new PedidoEntregadoSede(pedido.Id, pedido.DestinoEntrega, pedido.FechaCreacion,
            pedido.FechaEntrega ?? pedido.FechaCreacion, rendimiento.Monto, rendimiento.TiempoTrasladoMinutos);
    }

    // =====================================================================
    // Consultas globales
    // =====================================================================

    /// <summary>Por cada sede del grafo (por código): si hay datos y la fecha de la última actualización.</summary>
    public CoberturaSede[] ObtenerCobertura() => CalcularCobertura(ObtenerFuentes());

    /// <summary>
    /// Ingresos totales y por producto de toda la cadena, de mayor a menor ingreso (empate por código), con el aporte de cada
    /// sede. Complejidad: O(L log P) para acumular (L = renglones de ingresos de todas las sedes, P = productos) y
    /// O(P log P) para ordenar. Sin ventas → lista vacía y total 0.
    /// </summary>
    public ResultadoIngresosGlobales ObtenerIngresosPorProducto()
    {
        EstadisticasSede[] fuentes = ObtenerFuentes();
        IngresoProductoGlobal[] productos = RankingProductos(fuentes, out decimal total);
        return new ResultadoIngresosGlobales(total, productos, CalcularCobertura(fuentes));
    }

    /// <summary>Producto estrella de la cadena: el de mayores ingresos sumando todas las sedes. Empate → todos, por código.</summary>
    public ResultadoProductoEstrellaGlobal ObtenerProductoEstrella()
    {
        EstadisticasSede[] fuentes = ObtenerFuentes();
        IngresoProductoGlobal[] ranking = RankingProductos(fuentes, out _);
        var ganadores = new ListaEnlazada<IngresoProductoGlobal>();
        foreach (IngresoProductoGlobal producto in ranking)
        {
            if (producto.Ingresos != ranking[0].Ingresos)
            {
                break;   // El ranking está ordenado: lo que sigue ya es menor.
            }
            ganadores.AgregarAlFinal(producto);
        }
        return new ResultadoProductoEstrellaGlobal(ganadores.ToArray(), CalcularCobertura(fuentes));
    }

    /// <summary>
    /// Los <paramref name="cantidad"/> pedidos entregados de la cadena con PEOR rendimiento (₡ / min de traslado), de menor
    /// a mayor. Empate: el más antiguo, luego el código de sede y luego el Id. Tiempo 0 → fuera del ranking (aparte).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Si <paramref name="cantidad"/> ≤ 0.</exception>
    public ResultadoPeoresPedidosGlobales ObtenerPeoresPedidos(int cantidad)
    {
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), cantidad, "La cantidad de pedidos a mostrar debe ser mayor que cero.");
        }

        EstadisticasSede[] fuentes = ObtenerFuentes();
        var conTraslado = new ListaEnlazada<RendimientoPedidoGlobal>();
        var sinTraslado = new ListaEnlazada<RendimientoPedidoGlobal>();
        foreach (EstadisticasSede fuente in fuentes)
        {
            foreach (PedidoEntregadoSede pedido in fuente.ObtenerPedidosEntregados())
            {
                var rendimiento = new RendimientoPedidoGlobal(fuente.CodigoSede, pedido);
                (rendimiento.SinTraslado ? sinTraslado : conTraslado).AgregarAlFinal(rendimiento);
            }
        }

        // Mismo desempate para ambos listados: más antiguo, luego sede, luego Id.
        Comparacion<RendimientoPedidoGlobal> desempate = Comparadores.Luego(
            Comparadores.PorClave<RendimientoPedidoGlobal, DateTime>(r => r.Pedido.FechaCreacion),
            Comparadores.Luego<RendimientoPedidoGlobal>(
                (x, y) => string.CompareOrdinal(x.CodigoSede, y.CodigoSede),
                (x, y) => string.CompareOrdinal(x.IdPedido, y.IdPedido)));

        RendimientoPedidoGlobal[] ranking = conTraslado.ToArray();
        MergeSort.Ordenar(ranking, Comparadores.Luego(
            Comparadores.PorClave<RendimientoPedidoGlobal, decimal>(r => r.ColonesPorMinuto!.Value), desempate));
        RendimientoPedidoGlobal[] aparte = sinTraslado.ToArray();
        MergeSort.Ordenar(aparte, desempate);

        int tomar = cantidad < ranking.Length ? cantidad : ranking.Length;
        var peores = new RendimientoPedidoGlobal[tomar];
        for (int i = 0; i < tomar; i++)
        {
            peores[i] = ranking[i];
        }
        return new ResultadoPeoresPedidosGlobales(peores, aparte, ranking.Length, CalcularCobertura(fuentes));
    }

    // =====================================================================
    // Auxiliares
    // =====================================================================

    /// <summary>Acumulador mutable por producto (valor del AVL); se actualiza en sitio.</summary>
    private sealed class Acumulado
    {
        public Acumulado(string nombre)
        {
            Nombre = nombre;
        }

        public string Nombre;
        public int Unidades;
        public decimal Ingresos;
        public readonly ListaEnlazada<AporteSede> Aportes = new();
    }

    /// <summary>Instantánea propia más las copias remotas, ordenadas por código de sede (resultados deterministas).</summary>
    private EstadisticasSede[] ObtenerFuentes()
    {
        var fuentes = new ListaEnlazada<EstadisticasSede>();
        fuentes.AgregarAlFinal(CrearInstantaneaLocal());
        foreach (EstadisticasSede remota in _remotas.ObtenerEstadisticasRemotas())
        {
            if (remota.CodigoSede != CodigoSede)   // Defensa: la propia sede nunca cuenta dos veces.
            {
                fuentes.AgregarAlFinal(remota);
            }
        }
        EstadisticasSede[] arreglo = fuentes.ToArray();
        MergeSort.Ordenar(arreglo, (x, y) => string.CompareOrdinal(x.CodigoSede, y.CodigoSede));
        return arreglo;
    }

    private IngresoProductoGlobal[] RankingProductos(EstadisticasSede[] fuentes, out decimal total)
    {
        var porCodigo = new ArbolAVL<string, Acumulado>();
        total = 0m;
        foreach (EstadisticasSede fuente in fuentes)   // Por código de sede: los aportes quedan en ese orden.
        {
            foreach (IngresoProducto ingreso in fuente.ObtenerIngresos())
            {
                if (!porCodigo.IntentarBuscar(ingreso.CodigoProducto, out Acumulado? acumulado))
                {
                    acumulado = new Acumulado(ingreso.NombreProducto);
                    porCodigo.Insertar(ingreso.CodigoProducto, acumulado);
                }
                acumulado.Unidades += ingreso.UnidadesVendidas;
                acumulado.Ingresos += ingreso.Ingresos;
                acumulado.Aportes.AgregarAlFinal(new AporteSede(fuente.CodigoSede, ingreso.UnidadesVendidas, ingreso.Ingresos));
                total += ingreso.Ingresos;
            }
        }

        ParClaveValor<string, Acumulado>[] pares = porCodigo.RecorridoInOrden();
        var productos = new IngresoProductoGlobal[pares.Length];
        for (int i = 0; i < pares.Length; i++)
        {
            Acumulado datos = pares[i].Valor;
            productos[i] = new IngresoProductoGlobal(pares[i].Clave, datos.Nombre, datos.Unidades, datos.Ingresos, datos.Aportes.ToArray());
        }
        MergeSort.Ordenar(productos, Comparadores.Luego(
            Comparadores.Invertir(Comparadores.PorClave<IngresoProductoGlobal, decimal>(p => p.Ingresos)),
            (x, y) => string.CompareOrdinal(x.CodigoProducto, y.CodigoProducto)));
        return productos;
    }

    private CoberturaSede[] CalcularCobertura(EstadisticasSede[] fuentes)
    {
        var porSede = new ArbolAVL<string, EstadisticasSede>();
        foreach (EstadisticasSede fuente in fuentes)
        {
            porSede.InsertarOActualizar(fuente.CodigoSede, fuente);
        }

        Sede[] sedes = _grafo.ObtenerSedes();   // Ya vienen ordenadas por código.
        var cobertura = new CoberturaSede[sedes.Length];
        for (int i = 0; i < sedes.Length; i++)
        {
            Sede sede = sedes[i];
            bool esLocal = sede.Codigo == CodigoSede;
            bool hayDatos = esLocal || porSede.ContieneClave(sede.Codigo);
            DateTime? fecha = !esLocal && porSede.IntentarBuscar(sede.Codigo, out EstadisticasSede? remota)
                ? remota.FechaActualizacion
                : null;
            cobertura[i] = new CoberturaSede(sede.Codigo, sede.Nombre, esLocal, hayDatos, fecha);
        }
        return cobertura;
    }
}

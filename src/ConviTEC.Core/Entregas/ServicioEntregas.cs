using System;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Core.Entregas;

/// <summary>
/// Entregas de los pedidos de la sede (los que ella recibió y están PendienteEntrega), con el
/// <see cref="PlanificadorEntregas"/> voraz:
/// <list type="bullet">
/// <item>Consultas sin efectos: pendientes, siguiente entrega (paso a paso) y recorrido completo planificado.</item>
/// <item>Ejecución: <see cref="EjecutarSiguienteEntrega"/> (una parada) o <see cref="EjecutarRecorridoCompleto"/>.
/// Cada pedido entregado pasa a Entregado con FechaEntrega y TiempoTraslado (tiempo del tramo) y se registra su
/// <see cref="Venta"/> en la sede receptora. Todo se persiste.</item>
/// </list>
/// <para>
/// El stock ya se descontó al aceptar el pedido (fase 2 del protocolo de reservas), así que entregar no toca el inventario.
/// Las ejecuciones se serializan con un candado para que dos llamadas simultáneas no entreguen el mismo pedido.
/// </para>
/// <para>
/// Orden de guardado: primero el pedido (Entregado) y luego la venta. Si la sede se cae entre ambos, al arrancar
/// <see cref="RegistrarVentasFaltantes"/> genera las ventas que falten (es idempotente: una venta por pedido).
/// </para>
/// </summary>
public sealed class ServicioEntregas
{
    private readonly IRepositorioSede _repositorio;
    private readonly GrafoDistribucion _grafo;
    private readonly PlanificadorEntregas _planificador;
    private readonly ServicioInventario _inventario;
    private readonly ILogger<ServicioEntregas> _logger;
    private readonly object _candado = new();

    public ServicioEntregas(IRepositorioSede repositorio, GrafoDistribucion grafo, PlanificadorEntregas planificador,
        ServicioInventario inventario, ILogger<ServicioEntregas> logger)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _grafo = grafo ?? throw new ArgumentNullException(nameof(grafo));
        _planificador = planificador ?? throw new ArgumentNullException(nameof(planificador));
        _inventario = inventario ?? throw new ArgumentNullException(nameof(inventario));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string CodigoSede => _repositorio.CodigoSede;

    /// <summary>Vértice de la red donde está la sede (punto de partida de los recorridos).</summary>
    public string UbicacionSede => _grafo.ObtenerSede(CodigoSede).UbicacionNodo;

    // =====================================================================
    // Consultas (sin efectos)
    // =====================================================================

    /// <summary>
    /// Pedidos recibidos por esta sede en estado PendienteEntrega, del más antiguo al más nuevo. Salen del índice propio de
    /// pendientes del repositorio (se mantiene al confirmar, cancelar y entregar), no de recorrer todo el historial.
    /// </summary>
    public Pedido[] ObtenerPendientes()
    {
        var pendientes = new ListaEnlazada<Pedido>();
        foreach (Pedido pedido in _repositorio.ObtenerPedidosPendientes())
        {
            if (pedido.SedeReceptora == CodigoSede && pedido.Estado == EstadoPedido.PendienteEntrega)
            {
                pendientes.AgregarAlFinal(pedido);
            }
        }
        return pendientes.ToArray();
    }

    /// <summary>
    /// Pedidos pendientes que entran en la salida de <paramref name="salida"/>: solo los creados ANTES de esa hora. Los
    /// creados después esperan a la siguiente salida. Ordenados por Id, como <see cref="ObtenerPendientes"/>.
    /// </summary>
    public Pedido[] ObtenerPendientesParaSalida(DateTime salida)
    {
        var incluidos = new ListaEnlazada<Pedido>();
        foreach (Pedido pedido in ObtenerPendientes())
        {
            if (pedido.FechaCreacion < salida)
            {
                incluidos.AgregarAlFinal(pedido);
            }
        }
        return incluidos.ToArray();
    }

    /// <summary>Cuántos pedidos pendientes se crearon a la hora de <paramref name="salida"/> o después (no entran en ella).</summary>
    public int ContarPendientesPosterioresASalida(DateTime salida) => ObtenerPendientes().Length - ObtenerPendientesParaSalida(salida).Length;

    /// <summary>
    /// Próxima parada desde <paramref name="ubicacionActual"/> (por defecto, la sede) sin entregar nada. Con
    /// <paramref name="salida"/> solo se consideran los pedidos creados antes de esa salida; sin ella, todos los pendientes.
    /// </summary>
    public SiguienteEntrega CalcularSiguienteEntrega(string? ubicacionActual = null, int tiempoAcumuladoPrevio = 0, DateTime? salida = null)
    {
        Pedido[] pendientes = salida is DateTime hora ? ObtenerPendientesParaSalida(hora) : ObtenerPendientes();
        return _planificador.CalcularSiguienteEntrega(ubicacionActual ?? UbicacionSede, pendientes, tiempoAcumuladoPrevio);
    }

    /// <summary>
    /// Recorrido completo planificado desde la sede, sin entregar nada. Con <paramref name="salida"/> solo entran los pedidos
    /// creados antes de esa salida.
    /// </summary>
    public RecorridoEntregas PlanificarRecorrido(DateTime? salida = null)
    {
        Pedido[] pendientes = salida is DateTime hora ? ObtenerPendientesParaSalida(hora) : ObtenerPendientes();
        return _planificador.PlanificarRecorrido(UbicacionSede, pendientes);
    }

    // =====================================================================
    // Ejecución
    // =====================================================================

    /// <summary>
    /// Ejecuta UNA parada: la siguiente desde <paramref name="ubicacionActual"/> (por defecto, la sede).
    /// <paramref name="fechaSalida"/> es la hora de la salida programada (11:00, 15:00...); solo entran los pedidos creados
    /// antes de ella, y la llegada se calcula como salida + acumulado. Para continuar el recorrido, pase <see cref="ResultadoEntregas.UbicacionFinal"/> y
    /// <see cref="ResultadoEntregas.TiempoTotalMinutos"/> en la siguiente llamada.
    /// </summary>
    public ResultadoEntregas EjecutarSiguienteEntrega(DateTime fechaSalida, string? ubicacionActual = null, int tiempoAcumuladoPrevio = 0)
    {
        lock (_candado)
        {
            string desde = ubicacionActual ?? UbicacionSede;
            SiguienteEntrega siguiente = _planificador.CalcularSiguienteEntrega(desde, ObtenerPendientesParaSalida(fechaSalida), tiempoAcumuladoPrevio);
            string desdeCanonico = _grafo.ObtenerNombreCanonico(desde);
            if (!siguiente.HayEntrega)
            {
                return ResultadoEntregas.SinEntregas(desdeCanonico, siguiente.ObtenerNoEntregables());
            }

            ParadaEntrega parada = siguiente.Parada!;
            EstadoGuardadoPedido[] anteriores = CapturarEstados(new[] { parada });
            PlanificadorEntregas.RegistrarParada(parada, fechaSalida);
            Venta[] ventas = PersistirEntregas(new[] { parada }, anteriores);
            return new ResultadoEntregas(desdeCanonico, parada.Destino, new[] { parada }, ventas, siguiente.ObtenerNoEntregables());
        }
    }

    /// <summary>
    /// Planifica y ejecuta el recorrido completo desde la sede para la salida de <paramref name="fechaSalida"/> (solo los
    /// pedidos creados antes de esa hora).
    /// </summary>
    public ResultadoEntregas EjecutarRecorridoCompleto(DateTime fechaSalida)
    {
        lock (_candado)
        {
            RecorridoEntregas recorrido = _planificador.PlanificarRecorrido(UbicacionSede, ObtenerPendientesParaSalida(fechaSalida));
            if (recorrido.EstaVacio)
            {
                return ResultadoEntregas.SinEntregas(recorrido.UbicacionInicial, recorrido.ObtenerNoEntregables());
            }

            ParadaEntrega[] paradas = recorrido.ObtenerParadas();
            EstadoGuardadoPedido[] anteriores = CapturarEstados(paradas);
            PlanificadorEntregas.RegistrarEntregas(recorrido, fechaSalida);
            Venta[] ventas = PersistirEntregas(paradas, anteriores);
            _logger.LogInformation("Recorrido completado: {Paradas} parada(s), {Pedidos} pedido(s), {Minutos} min.",
                paradas.Length, ventas.Length, recorrido.TiempoTotalMinutos);
            return new ResultadoEntregas(recorrido.UbicacionInicial, recorrido.UbicacionFinal, paradas, ventas,
                recorrido.ObtenerNoEntregables());
        }
    }

    /// <summary>
    /// Genera la venta de cada pedido propio Entregado que no la tenga (p. ej. si la sede se cayó entre guardar el pedido
    /// y su venta). Devuelve cuántas creó. Se llama al arrancar.
    /// </summary>
    public int RegistrarVentasFaltantes()
    {
        lock (_candado)
        {
            var conVenta = new ArbolAVL<string, bool>();
            foreach (Venta venta in _repositorio.ObtenerVentas())
            {
                conVenta.InsertarOActualizar(venta.IdPedido, true);
            }

            int creadas = 0;
            foreach (Pedido pedido in _repositorio.ObtenerPedidos())
            {
                if (pedido.SedeReceptora == CodigoSede && pedido.Estado == EstadoPedido.Entregado && !conVenta.ContieneClave(pedido.Id))
                {
                    _repositorio.RegistrarVenta(CrearVenta(pedido));
                    creadas++;
                    _logger.LogWarning("Se generó la venta faltante del pedido entregado {Pedido}.", pedido.Id);
                }
            }
            return creadas;
        }
    }

    // =====================================================================
    // Auxiliares
    // =====================================================================

    /// <summary>Pedidos de las paradas, en orden de parada y, dentro de cada una, el de la parada.</summary>
    private static Pedido[] AplanarPedidos(ParadaEntrega[] paradas)
    {
        var pedidos = new ListaEnlazada<Pedido>();
        foreach (ParadaEntrega parada in paradas)
        {
            foreach (Pedido pedido in parada.ObtenerPedidos())
            {
                pedidos.AgregarAlFinal(pedido);
            }
        }
        return pedidos.ToArray();
    }

    /// <summary>Estado de cada pedido de las paradas ANTES de marcarlos como entregados (mismo orden que <see cref="AplanarPedidos"/>).</summary>
    private static EstadoGuardadoPedido[] CapturarEstados(ParadaEntrega[] paradas)
    {
        Pedido[] pedidos = AplanarPedidos(paradas);
        var estados = new EstadoGuardadoPedido[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            estados[i] = pedidos[i].CapturarEstado();
        }
        return estados;
    }

    /// <summary>
    /// Guarda los pedidos entregados y sus ventas UNO por UNO. El planificador ya los marcó como Entregado en memoria; como
    /// cada escritura de pedidos.json incluye todos los pedidos en memoria, primero se devuelven a su estado anterior y se
    /// van aplicando y guardando de a uno. Si una escritura falla, ese pedido y los que faltan vuelven en memoria a como
    /// estaban (siguen PendienteEntrega, igual que en disco), los ya guardados quedan entregados con su venta, y se
    /// relanza el error (L-03).
    /// </summary>
    private Venta[] PersistirEntregas(ParadaEntrega[] paradas, EstadoGuardadoPedido[] anteriores)
    {
        Pedido[] pedidos = AplanarPedidos(paradas);
        var entregados = new EstadoGuardadoPedido[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            entregados[i] = pedidos[i].CapturarEstado();
            pedidos[i].RestaurarEstado(anteriores[i]);
        }

        var ventas = new ListaEnlazada<Venta>();
        int guardados = 0;   // Pedidos ya guardados como Entregado en disco.
        try
        {
            for (int i = 0; i < pedidos.Length; i++)
            {
                Pedido pedido = pedidos[i];
                pedido.RestaurarEstado(entregados[i]);
                _repositorio.ActualizarPedido(pedido);
                guardados = i + 1;

                // Ya está guardado como Entregado: si falla la venta, el pedido se queda así y RegistrarVentasFaltantes la completa.
                Venta venta = CrearVenta(pedido);
                _repositorio.RegistrarVenta(venta);
                ventas.AgregarAlFinal(venta);
                _logger.LogInformation("Pedido {Pedido} entregado en {Destino}; venta ₡{Monto:N0}.", pedido.Id, pedido.DestinoEntrega, venta.MontoTotal);
            }
        }
        catch (ErrorPersistenciaException)
        {
            // Los pedidos que no se llegaron a guardar vuelven en memoria a PendienteEntrega: memoria y disco coinciden.
            for (int i = guardados; i < pedidos.Length; i++)
            {
                pedidos[i].RestaurarEstado(anteriores[i]);
            }
            throw;
        }
        return ventas.ToArray();
    }

    /// <summary>
    /// Venta del pedido en la sede receptora. Las líneas partidas (mismo producto y precio desde varias sedes) se combinan
    /// en una sola línea de venta. El nombre del producto se toma del catálogo global; si no aparece, se usa el código.
    /// </summary>
    private Venta CrearVenta(Pedido pedido)
    {
        var claves = new ListaEnlazada<string>();                 // Orden de aparición de cada (producto, precio).
        var cantidades = new ArbolAVL<string, int>();
        var datos = new ArbolAVL<string, LineaPedido>();
        foreach (LineaPedido linea in pedido.ObtenerDetalle())
        {
            string clave = $"{linea.CodigoProducto}|{linea.PrecioUnitario}";
            if (cantidades.IntentarBuscar(clave, out int acumulada))
            {
                cantidades.Actualizar(clave, acumulada + linea.Cantidad);
            }
            else
            {
                cantidades.Insertar(clave, linea.Cantidad);
                datos.Insertar(clave, linea);
                claves.AgregarAlFinal(clave);
            }
        }

        ArbolAVL<string, string> nombres = NombresDeProductos();
        string[] orden = claves.ToArray();
        var lineasVenta = new LineaVenta[orden.Length];
        for (int i = 0; i < orden.Length; i++)
        {
            LineaPedido linea = datos.Buscar(orden[i]);
            string nombre = nombres.IntentarBuscar(linea.CodigoProducto, out string? encontrado) ? encontrado : linea.CodigoProducto;
            lineasVenta[i] = new LineaVenta(linea.CodigoProducto, nombre, cantidades.Buscar(orden[i]), linea.PrecioUnitario);
        }
        return new Venta(pedido.Id, CodigoSede, pedido.FechaEntrega ?? DateTime.Now, lineasVenta);
    }

    private ArbolAVL<string, string> NombresDeProductos()
    {
        var nombres = new ArbolAVL<string, string>();
        foreach (DisponibilidadProducto producto in _inventario.ObtenerCatalogoGlobal())
        {
            nombres.Insertar(producto.Producto.Codigo, producto.Producto.Nombre);
        }
        return nombres;
    }
}

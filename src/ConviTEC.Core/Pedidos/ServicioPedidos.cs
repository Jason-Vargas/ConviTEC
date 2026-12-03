using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Red;
using ConviTEC.Core.Reservas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Sedes;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Core.Pedidos;

/// <summary>
/// Registro de pedidos en la sede receptora. Flujo de <see cref="RegistrarPedidoAsync"/>:
/// <list type="number">
/// <item><b>Validar la entrada</b>: al menos una línea, cantidades &gt; 0, productos del catálogo global y destino
/// existente en la red. Se reportan TODOS los errores; no se crea pedido ni se consume un Id.</item>
/// <item><b>Alcanzabilidad del DESTINO</b>: si el destino de entrega no es alcanzable desde la sede, se rechaza explicando
/// su componente (p. ej. "Liberia solo puede entregar en su componente: Liberia, Cañas"). Es lo único que limita la red:
/// el enunciado dice que una sede aislada puede abastecerse del inventario global, pero sus vehículos solo entregan en
/// destinos alcanzables.</item>
/// <item><b>Abastecimiento</b> (<see cref="PlanificadorAbastecimiento"/>): local primero; luego las demás sedes de
/// mayor disponibilidad (estén o no conectadas por el grafo), partiendo cantidades. Si la disponibilidad global no
/// alcanza, se rechaza.</item>
/// <item><b>Reservar</b> (fase 1, <see cref="CoordinadorReservas"/>): si alguna sede rechaza o no responde, el
/// coordinador libera TODO y el pedido queda Cancelado con el motivo.</item>
/// <item><b>Confirmar</b> (fase 2) en todas las participantes → PendienteEntrega (stock descontado).</item>
/// </list>
/// Los rechazos posteriores a la validación quedan guardados como pedidos Cancelado (historial y estadísticas).
/// El pedido se guarda en estado Reservando ANTES de reservar: si la sede se cae a mitad, <see cref="RecuperarAsync"/>
/// lo encuentra al volver, lo cancela y libera sus reservas.
/// </summary>
public sealed class ServicioPedidos
{
    /// <summary>Motivo con que se cancelan los pedidos que quedaron a medio reservar.</summary>
    public const string MotivoInterrumpido = "Interrumpido: la sede se reinició mientras reservaba el pedido.";

    private readonly IRepositorioSede _repositorio;
    private readonly GrafoDistribucion _grafo;
    private readonly ServicioInventario _inventario;
    private readonly CoordinadorReservas _coordinador;
    private readonly ILogger<ServicioPedidos> _logger;
    private readonly Func<DateTime> _reloj;

    // Pedidos que este proceso está registrando ahora mismo: la recuperación no debe tocarlos.
    private readonly object _candadoEnCurso = new();
    private readonly ArbolAVL<string, bool> _enCurso = new();

    public ServicioPedidos(IRepositorioSede repositorio, GrafoDistribucion grafo, ServicioInventario inventario,
        CoordinadorReservas coordinador, ILogger<ServicioPedidos> logger, Func<DateTime>? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _grafo = grafo ?? throw new ArgumentNullException(nameof(grafo));
        _inventario = inventario ?? throw new ArgumentNullException(nameof(inventario));
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? (() => DateTime.Now);
    }

    public string CodigoSede => _repositorio.CodigoSede;

    /// <summary>Todos los pedidos guardados en la sede, ordenados por Id.</summary>
    public Pedido[] ObtenerPedidos() => _repositorio.ObtenerPedidos();

    public async Task<ResultadoRegistroPedido> RegistrarPedidoAsync(LineaSolicitud[] lineas, string destino,
        CancellationToken cancelacion = default)
    {
        // ---------- 1. Validación de la entrada ----------
        ArbolAVL<string, DisponibilidadProducto> catalogo = IndexarCatalogo();
        var errores = new ListaEnlazada<string>();
        LineaSolicitud[] combinadas = ValidarLineas(lineas, catalogo, errores);
        if (string.IsNullOrWhiteSpace(destino))
        {
            errores.AgregarAlFinal("Debe indicar el destino de entrega.");
        }
        else if (!_grafo.ContieneVertice(destino))
        {
            errores.AgregarAlFinal($"El destino '{destino.Trim()}' no existe en la red de distribución.");
        }

        if (!errores.EstaVacia)
        {
            _logger.LogInformation("Pedido inválido rechazado: {Errores}", string.Join(" ", errores.ToArray()));
            return ResultadoRegistroPedido.CrearInvalido(errores.ToArray());
        }

        Sede sede = _grafo.ObtenerSede(CodigoSede);
        string destinoCanonico = _grafo.ObtenerNombreCanonico(destino);
        var pedido = new Pedido(_repositorio.GenerarIdPedido(), _reloj(), sede.Codigo, destinoCanonico);

        // ---------- 2. Alcanzabilidad del destino ----------
        if (!_grafo.EsAlcanzable(sede.UbicacionNodo, destinoCanonico))
        {
            string componente = string.Join(", ", _grafo.ObtenerAlcanzables(sede.UbicacionNodo));
            return RechazarSinReservas(pedido,
                $"El destino '{destinoCanonico}' no es alcanzable desde {sede.Nombre}: " +
                $"{sede.Nombre} solo puede entregar en su componente: {componente}.");
        }

        // ---------- 3. Qué sede aporta cada producto ----------
        var disponibilidades = new DisponibilidadProducto[combinadas.Length];
        for (int i = 0; i < combinadas.Length; i++)
        {
            disponibilidades[i] = catalogo.Buscar(combinadas[i].CodigoProducto!);
        }
        PlanAbastecimiento plan = PlanificadorAbastecimiento.Planificar(sede.Codigo, combinadas, disponibilidades);
        if (!plan.Suficiente)
        {
            return RechazarSinReservas(pedido, plan.Motivo!);
        }

        foreach (LineaPedido linea in plan.ObtenerLineas())
        {
            pedido.AgregarLinea(linea);
        }

        // ---------- 4 y 5. Reservar y confirmar (dos fases) ----------
        MarcarEnCurso(pedido.Id, true);
        try
        {
            _repositorio.AgregarPedido(pedido); // Reservando: queda registro si la sede se cae a mitad.

            ResultadoReservaDistribuida reserva = await _coordinador
                .ReservarAsync(pedido.Id, plan.ObtenerAsignaciones(), cancelacion).ConfigureAwait(false);
            if (!reserva.Exitosa)
            {
                CambiarYGuardar(pedido, p => p.Cancelar(reserva.Motivo ?? "No se pudo reservar en todas las sedes."));
                _logger.LogInformation("Pedido {Pedido} rechazado: {Motivo}", pedido.Id, pedido.MotivoRechazo);
                return ResultadoRegistroPedido.CrearRechazado(pedido);
            }

            string[] sedes = plan.ObtenerSedes();
            ResultadoFaseDos confirmacion = await _coordinador.ConfirmarAsync(pedido.Id, sedes, cancelacion).ConfigureAwait(false);
            CambiarYGuardar(pedido, p => p.Confirmar());

            var advertencias = new ListaEnlazada<string>();
            if (!confirmacion.Completo)
            {
                advertencias.AgregarAlFinal(
                    $"La confirmación a {string.Join(", ", confirmacion.ObtenerSedesConError())} quedó pendiente por falta de " +
                    "conexión; se reenviará automáticamente al reconectar (sus unidades siguen reservadas).");
            }

            _logger.LogInformation("Pedido {Pedido} aceptado: sedes {Sedes}, destino {Destino}.", pedido.Id, string.Join(", ", sedes), destinoCanonico);
            return ResultadoRegistroPedido.CrearAceptado(pedido,
                $"Pedido {pedido.Id} aceptado: {pedido.CantidadLineas} línea(s) desde {string.Join(", ", sedes)}, " +
                $"total ₡{pedido.MontoTotal:N0}. Pendiente de entrega en {destinoCanonico}.",
                advertencias.ToArray());
        }
        finally
        {
            MarcarEnCurso(pedido.Id, false);
        }
    }

    /// <summary>
    /// Se ejecuta al (re)conectar con RabbitMQ:
    /// <list type="bullet">
    /// <item>Pedidos propios en Reservando que no se están registrando ahora (quedaron a medias por un reinicio):
    /// se cancelan y se envía LiberarReserva a sus sedes (si alguna nunca reservó, deja una lápida).</item>
    /// <item>Pedidos propios PendienteEntrega: se reenvía ConfirmarReserva a sus sedes. Es idempotente, y cubre el caso de
    /// una confirmación que no se pudo publicar porque el broker estaba caído.</item>
    /// </list>
    /// </summary>
    public async Task<ResultadoRecuperacion> RecuperarAsync(CancellationToken cancelacion = default)
    {
        int cancelados = 0;
        int reconfirmados = 0;

        foreach (Pedido pedido in _repositorio.ObtenerPedidos())
        {
            if (pedido.SedeReceptora != CodigoSede)
            {
                continue;
            }

            string[] sedes = pedido.ObtenerSedesParticipantes();
            if (pedido.Estado == EstadoPedido.Reservando && !EstaEnCurso(pedido.Id))
            {
                CambiarYGuardar(pedido, p => p.Cancelar(MotivoInterrumpido));
                await _coordinador.LiberarAsync(pedido.Id, sedes, MotivoInterrumpido, cancelacion).ConfigureAwait(false);
                cancelados++;
                _logger.LogWarning("Pedido {Pedido} quedó a medio reservar: cancelado y reservas liberadas.", pedido.Id);
            }
            else if (pedido.Estado == EstadoPedido.PendienteEntrega && sedes.Length > 0)
            {
                await _coordinador.ConfirmarAsync(pedido.Id, sedes, cancelacion).ConfigureAwait(false);
                reconfirmados++;
            }
        }
        return new ResultadoRecuperacion(cancelados, reconfirmados);
    }

    // =====================================================================
    // Auxiliares
    // =====================================================================

    /// <summary>Valida las líneas y combina productos repetidos (se suman las cantidades).</summary>
    private static LineaSolicitud[] ValidarLineas(LineaSolicitud[]? lineas, ArbolAVL<string, DisponibilidadProducto> catalogo,
        ListaEnlazada<string> errores)
    {
        if (lineas is null || lineas.Length == 0)
        {
            errores.AgregarAlFinal("El pedido debe incluir al menos un producto.");
            return Array.Empty<LineaSolicitud>();
        }

        var cantidades = new ArbolAVL<string, int>();
        for (int i = 0; i < lineas.Length; i++)
        {
            LineaSolicitud? linea = lineas[i];
            if (linea is null || string.IsNullOrWhiteSpace(linea.CodigoProducto))
            {
                errores.AgregarAlFinal($"La línea {i + 1} no indica el producto.");
                continue;
            }

            string codigo = linea.CodigoProducto.Trim().ToUpperInvariant();
            if (linea.Cantidad <= 0)
            {
                errores.AgregarAlFinal($"La cantidad de {codigo} debe ser mayor que cero.");
                continue;
            }
            if (!catalogo.ContieneClave(codigo))
            {
                errores.AgregarAlFinal($"El producto '{codigo}' no existe en el catálogo.");
                continue;
            }

            int previa = cantidades.IntentarBuscar(codigo, out int acumulada) ? acumulada : 0;
            cantidades.InsertarOActualizar(codigo, previa + linea.Cantidad);
        }

        var pares = cantidades.RecorridoInOrden();
        var combinadas = new LineaSolicitud[pares.Length];
        for (int i = 0; i < pares.Length; i++)
        {
            combinadas[i] = new LineaSolicitud(pares[i].Clave, pares[i].Valor);
        }
        return combinadas;
    }

    private ArbolAVL<string, DisponibilidadProducto> IndexarCatalogo()
    {
        var indice = new ArbolAVL<string, DisponibilidadProducto>();
        foreach (DisponibilidadProducto producto in _inventario.ObtenerCatalogoGlobal())
        {
            indice.Insertar(producto.Producto.Codigo, producto);
        }
        return indice;
    }

    /// <summary>
    /// Aplica una transición al pedido y la guarda. Si la escritura falla (<see cref="ErrorPersistenciaException"/>), el
    /// pedido vuelve en memoria al estado que tenía antes, para que memoria y disco no queden distintos (L-03): el cambio
    /// solo "vale" si se pudo guardar. La excepción se relanza para que quien llama sepa que no se guardó.
    /// </summary>
    private void CambiarYGuardar(Pedido pedido, Action<Pedido> transicion)
    {
        EstadoGuardadoPedido anterior = pedido.CapturarEstado();
        transicion(pedido);
        try
        {
            _repositorio.ActualizarPedido(pedido);
        }
        catch (ErrorPersistenciaException)
        {
            pedido.RestaurarEstado(anterior);
            throw;
        }
    }

    /// <summary>Rechazo antes de reservar: el pedido se guarda Cancelado con el motivo.</summary>
    private ResultadoRegistroPedido RechazarSinReservas(Pedido pedido, string motivo)
    {
        pedido.Cancelar(motivo);
        _repositorio.AgregarPedido(pedido);
        _logger.LogInformation("Pedido {Pedido} rechazado: {Motivo}", pedido.Id, motivo);
        return ResultadoRegistroPedido.CrearRechazado(pedido);
    }

    private void MarcarEnCurso(string idPedido, bool enCurso)
    {
        lock (_candadoEnCurso)
        {
            if (enCurso)
            {
                _enCurso.InsertarOActualizar(idPedido, true);
            }
            else
            {
                _enCurso.Eliminar(idPedido);
            }
        }
    }

    private bool EstaEnCurso(string idPedido)
    {
        lock (_candadoEnCurso)
        {
            return _enCurso.ContieneClave(idPedido);
        }
    }
}

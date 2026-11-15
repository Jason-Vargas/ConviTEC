using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Core.Reservas;

/// <summary>
/// Lado PARTICIPANTE del protocolo de dos fases: la única pieza que modifica el inventario local de la sede.
/// <para>
/// REGLA: solo la sede dueña modifica su inventario. Las demás sedes solo actualizan su COPIA (inventario global)
/// al recibir ActualizacionInventario. Por eso, después de cada cambio aplicado, se difunde la instantánea del stock.
/// </para>
/// <list type="bullet">
/// <item><b>Reservar</b> (fase 1): todo o nada; aparta CantidadReservada en cada producto.</item>
/// <item><b>Confirmar</b> (fase 2 éxito): descuenta definitivamente lo reservado.</item>
/// <item><b>Liberar</b> (fase 2 aborto): devuelve lo reservado a disponible.</item>
/// </list>
/// <para>
/// <b>Concurrencia</b>: un <see cref="SemaphoreSlim"/> serializa las operaciones, así dos pedidos concurrentes
/// (de la API local o de otras sedes) nunca reservan el mismo stock.
/// </para>
/// <para>
/// <b>Idempotencia</b>: (1) un IdMensaje ya procesado no se aplica de nuevo; (2) además, cada operación se decide
/// según el estado de la reserva del pedido, así un reintento con otro IdMensaje tampoco duplica nada.
/// </para>
/// <para>
/// <b>Persistencia</b>: cada cambio se guarda con <see cref="IRepositorioSede.GuardarOperacionReserva"/>
/// (inventario + reserva + IdMensaje en una sola escritura), así las reservas sobreviven a un reinicio.
/// Se modifican COPIAS de los ítems: si la escritura falla, el inventario en memoria queda intacto.
/// </para>
/// </summary>
public sealed class ParticipanteReservas
{
    private readonly IRepositorioSede _repositorio;
    private readonly IBusMensajes _bus;
    private readonly ILogger<ParticipanteReservas> _logger;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);

    public ParticipanteReservas(IRepositorioSede repositorio, IBusMensajes bus, ILogger<ParticipanteReservas> logger)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string CodigoSede => _repositorio.CodigoSede;

    // =====================================================================
    // Fase 1: reservar
    // =====================================================================

    /// <summary>
    /// Intenta apartar TODAS las líneas; si alguna no alcanza, no aparta ninguna y responde rechazo con lo disponible.
    /// Los datos vienen de otra sede, así que una solicitud inválida se responde como rechazo (no lanza excepción).
    /// </summary>
    public async Task<RespuestaReservaCarga> ReservarAsync(string idPedido, string sedeCoordinadora,
        LineaSolicitadaCarga?[]? lineas, string? idMensaje, CancellationToken cancelacion = default)
    {
        string? errorValidacion = ValidarSolicitud(idPedido, sedeCoordinadora, lineas);
        if (errorValidacion is not null)
        {
            _logger.LogWarning("Solicitud de reserva inválida de {Sede} para {Pedido}: {Error}", sedeCoordinadora, idPedido, errorValidacion);
            return Rechazo(idPedido, $"Solicitud inválida: {errorValidacion}", Array.Empty<ResultadoLineaCarga>());
        }

        string pedido = idPedido.Trim().ToUpperInvariant();
        bool inventarioCambio = false;
        RespuestaReservaCarga respuesta;

        await _cerrojo.WaitAsync(cancelacion).ConfigureAwait(false);
        try
        {
            // Idempotencia por pedido: si ya hay reserva, se responde según su estado sin tocar el inventario.
            if (_repositorio.IntentarObtenerReserva(pedido, out ReservaInventario? existente))
            {
                return RespuestaDesdeReservaExistente(existente);
            }

            ResultadoLineaCarga[] resultados = EvaluarDisponibilidad(lineas!, out bool alcanza, out string? motivoRechazo);
            if (!alcanza)
            {
                _logger.LogInformation("Reserva rechazada para {Pedido}: {Motivo}", pedido, motivoRechazo);
                return Rechazo(pedido, motivoRechazo!, resultados);
            }

            // Se reservan COPIAS de los ítems; el repositorio las reemplaza solo si la escritura tiene éxito.
            var copias = new ItemInventario[lineas!.Length];
            var lineasReserva = new LineaReserva[lineas.Length];
            for (int i = 0; i < lineas.Length; i++)
            {
                ItemInventario original = _repositorio.ObtenerItem(lineas[i]!.CodigoProducto!);
                copias[i] = Copiar(original);
                copias[i].Reservar(lineas[i]!.Cantidad);
                lineasReserva[i] = new LineaReserva(original.CodigoProducto, lineas[i]!.Cantidad);
                resultados[i].CantidadReservada = lineas[i]!.Cantidad;
                resultados[i].CantidadDisponible = copias[i].Disponible;
            }

            var reserva = new ReservaInventario(pedido, sedeCoordinadora, lineasReserva, DateTime.UtcNow);
            _repositorio.GuardarOperacionReserva(copias, reserva, idMensaje);
            inventarioCambio = true;
            _logger.LogInformation("Reservadas {Lineas} línea(s) para el pedido {Pedido} de {Sede}", lineas.Length, pedido, sedeCoordinadora);
            respuesta = new RespuestaReservaCarga { IdPedido = pedido, Aceptada = true, Lineas = resultados };
        }
        finally
        {
            _cerrojo.Release();
            if (inventarioCambio)
            {
                await PublicarInventarioAsync(null, cancelacion).ConfigureAwait(false);
            }
        }
        return respuesta;
    }

    // =====================================================================
    // Fase 2: confirmar o liberar
    // =====================================================================

    /// <summary>Descuenta definitivamente lo reservado para el pedido.</summary>
    public async Task<ResultadoOperacionReserva> ConfirmarAsync(string idPedido, string? idMensaje, CancellationToken cancelacion = default)
    {
        string pedido = NormalizarPedido(idPedido);
        ResultadoOperacionReserva resultado;

        await _cerrojo.WaitAsync(cancelacion).ConfigureAwait(false);
        try
        {
            if (YaProcesado(idMensaje))
            {
                return ResultadoOperacionReserva.YaAplicada;
            }

            if (!_repositorio.IntentarObtenerReserva(pedido, out ReservaInventario? reserva))
            {
                _logger.LogError("Se pidió confirmar el pedido {Pedido}, pero no hay reserva en {Sede}.", pedido, CodigoSede);
                RegistrarProcesado(idMensaje);
                return ResultadoOperacionReserva.ReservaInexistente;
            }

            switch (reserva.Estado)
            {
                case EstadoReserva.Confirmada:
                    RegistrarProcesado(idMensaje);
                    return ResultadoOperacionReserva.YaAplicada;
                case EstadoReserva.Liberada:
                    _logger.LogError("Se pidió confirmar el pedido {Pedido}, pero su reserva ya fue liberada.", pedido);
                    RegistrarProcesado(idMensaje);
                    return ResultadoOperacionReserva.EstadoIncompatible;
            }

            resultado = AplicarSobreLineas(reserva, (item, cantidad) => item.ConfirmarSalida(cantidad),
                reserva.Confirmar(DateTime.UtcNow), idMensaje, "confirmar");
        }
        finally
        {
            _cerrojo.Release();
        }

        if (resultado == ResultadoOperacionReserva.Aplicada)
        {
            _logger.LogInformation("Reserva del pedido {Pedido} confirmada en {Sede}.", pedido, CodigoSede);
            await PublicarInventarioAsync(null, cancelacion).ConfigureAwait(false);
        }
        return resultado;
    }

    /// <summary>
    /// Devuelve a disponible lo reservado. Si no había reserva deja una lápida, para rechazar una solicitud que llegue tarde.
    /// </summary>
    public async Task<ResultadoOperacionReserva> LiberarAsync(string idPedido, string sedeCoordinadora, string? motivo,
        string? idMensaje, CancellationToken cancelacion = default)
    {
        string pedido = NormalizarPedido(idPedido);
        string coordinadora = string.IsNullOrWhiteSpace(sedeCoordinadora) ? CodigoSede : sedeCoordinadora;
        ResultadoOperacionReserva resultado;

        await _cerrojo.WaitAsync(cancelacion).ConfigureAwait(false);
        try
        {
            if (YaProcesado(idMensaje))
            {
                return ResultadoOperacionReserva.YaAplicada;
            }

            if (!_repositorio.IntentarObtenerReserva(pedido, out ReservaInventario? reserva))
            {
                ReservaInventario lapida = ReservaInventario.CrearLapida(pedido, coordinadora, DateTime.UtcNow, motivo);
                _repositorio.GuardarOperacionReserva(Array.Empty<ItemInventario>(), lapida, idMensaje);
                _logger.LogInformation("Liberación del pedido {Pedido} sin reserva previa: se registró lápida.", pedido);
                return ResultadoOperacionReserva.ReservaInexistente;
            }

            switch (reserva.Estado)
            {
                case EstadoReserva.Liberada:
                    RegistrarProcesado(idMensaje);
                    return ResultadoOperacionReserva.YaAplicada;
                case EstadoReserva.Confirmada:
                    _logger.LogError("Se pidió liberar el pedido {Pedido}, pero su reserva ya fue confirmada (despachada).", pedido);
                    RegistrarProcesado(idMensaje);
                    return ResultadoOperacionReserva.EstadoIncompatible;
            }

            resultado = AplicarSobreLineas(reserva, (item, cantidad) => item.LiberarReserva(cantidad),
                reserva.Liberar(DateTime.UtcNow, motivo), idMensaje, "liberar");
        }
        finally
        {
            _cerrojo.Release();
        }

        if (resultado == ResultadoOperacionReserva.Aplicada)
        {
            _logger.LogInformation("Reserva del pedido {Pedido} liberada en {Sede}.", pedido, CodigoSede);
            await PublicarInventarioAsync(null, cancelacion).ConfigureAwait(false);
        }
        return resultado;
    }

    // =====================================================================
    // Reabastecimiento (también pasa por aquí: es el único que modifica el inventario)
    // =====================================================================

    /// <summary>
    /// Suma unidades a un producto que la sede ya tiene. Lanza <c>ElementoNoEncontradoException</c> si no lo tiene
    /// y ArgumentOutOfRangeException si <paramref name="unidades"/> ≤ 0. Persiste y difunde el inventario.
    /// </summary>
    public async Task<ItemInventario> AgregarExistenciasAsync(string codigoProducto, int unidades, CancellationToken cancelacion = default)
    {
        if (unidades <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unidades), unidades, "Las unidades a agregar deben ser mayores que cero.");
        }

        ItemInventario actualizado;
        await _cerrojo.WaitAsync(cancelacion).ConfigureAwait(false);
        try
        {
            actualizado = Copiar(_repositorio.ObtenerItem(codigoProducto));
            actualizado.AgregarExistencias(unidades);
            _repositorio.GuardarItem(actualizado);
        }
        finally
        {
            _cerrojo.Release();
        }

        _logger.LogInformation("Se agregaron {Unidades} unidades de {Producto} en {Sede}.", unidades, actualizado.CodigoProducto, CodigoSede);
        await PublicarInventarioAsync(null, cancelacion).ConfigureAwait(false);
        return actualizado;
    }

    /// <summary>
    /// Registra en la sede un producto que no tenía (cantidad inicial ≥ 0). Lanza <c>ClaveDuplicadaException</c> si ya
    /// lo tiene. Persiste y difunde el inventario.
    /// </summary>
    public async Task<ItemInventario> RegistrarProductoAsync(Producto producto, int cantidadInicial, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(producto);
        var nuevo = new ItemInventario(producto, cantidadInicial); // Valida cantidad ≥ 0.

        await _cerrojo.WaitAsync(cancelacion).ConfigureAwait(false);
        try
        {
            if (_repositorio.IntentarObtenerItem(producto.Codigo, out _))
            {
                throw new ClaveDuplicadaException(producto.Codigo);
            }
            _repositorio.GuardarItem(nuevo);
        }
        finally
        {
            _cerrojo.Release();
        }

        _logger.LogInformation("Producto {Producto} registrado en {Sede} con {Cantidad} unidades.", producto.Codigo, CodigoSede, cantidadInicial);
        await PublicarInventarioAsync(null, cancelacion).ConfigureAwait(false);
        return nuevo;
    }

    // =====================================================================
    // Inventario publicado
    // =====================================================================

    /// <summary>Instantánea del stock DISPONIBLE (cantidad - reservada) de la sede, para enviar a las demás.</summary>
    public ActualizacionInventarioCarga CrearInstantanea()
    {
        ItemInventario[] items = _repositorio.ObtenerInventario();
        var existencias = new ExistenciaPublicadaCarga?[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            existencias[i] = new ExistenciaPublicadaCarga
            {
                CodigoProducto = items[i].CodigoProducto,
                Nombre = items[i].Producto.Nombre,
                Descripcion = items[i].Producto.Descripcion,
                Categoria = items[i].Producto.Categoria,
                Precio = items[i].Producto.Precio,
                CantidadDisponible = items[i].Disponible,
            };
        }
        return new ActualizacionInventarioCarga { Existencias = existencias };
    }

    /// <summary>
    /// Publica la instantánea: a todas (difusión) si <paramref name="sedeDestino"/> es null, o solo a esa sede.
    /// Mejor esfuerzo: si el broker no está disponible se registra y se continúa (la siguiente publicación corrige).
    /// </summary>
    public async Task PublicarInventarioAsync(string? sedeDestino, CancellationToken cancelacion = default)
    {
        try
        {
            await _bus.PublicarAsync(MensajeSede.Crear(CodigoSede, sedeDestino, CrearInstantanea()), cancelacion).ConfigureAwait(false);
        }
        catch (ComunicacionNoDisponibleException ex)
        {
            _logger.LogWarning("No se pudo publicar el inventario de {Sede}: {Error}", CodigoSede, ex.Message);
        }
    }

    // =====================================================================
    // Auxiliares
    // =====================================================================

    /// <summary>Aplica una operación a copias de los ítems de cada línea y guarda todo en una escritura.</summary>
    private ResultadoOperacionReserva AplicarSobreLineas(ReservaInventario reserva, Action<ItemInventario, int> operacion,
        ReservaInventario reservaNueva, string? idMensaje, string descripcion)
    {
        LineaReserva[] lineas = reserva.ObtenerLineas();
        var copias = new ItemInventario[lineas.Length];
        try
        {
            for (int i = 0; i < lineas.Length; i++)
            {
                copias[i] = Copiar(_repositorio.ObtenerItem(lineas[i].CodigoProducto));
                operacion(copias[i], lineas[i].Cantidad);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.Collections.Generic.KeyNotFoundException)
        {
            // El inventario no coincide con la reserva (p. ej. producto eliminado): no se toca nada.
            _logger.LogError(ex, "No se pudo {Operacion} la reserva del pedido {Pedido}: inventario inconsistente.", descripcion, reserva.IdPedido);
            return ResultadoOperacionReserva.EstadoIncompatible;
        }

        _repositorio.GuardarOperacionReserva(copias, reservaNueva, idMensaje);
        return ResultadoOperacionReserva.Aplicada;
    }

    private RespuestaReservaCarga RespuestaDesdeReservaExistente(ReservaInventario reserva)
    {
        if (reserva.Estado == EstadoReserva.Liberada)
        {
            return Rechazo(reserva.IdPedido, "La reserva de este pedido ya fue liberada (el pedido se abortó).",
                Array.Empty<ResultadoLineaCarga>());
        }

        // Reservada o Confirmada: la solicitud repetida recibe la misma respuesta positiva.
        LineaReserva[] lineas = reserva.ObtenerLineas();
        var resultados = new ResultadoLineaCarga?[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            int disponible = _repositorio.IntentarObtenerItem(lineas[i].CodigoProducto, out ItemInventario? item) ? item.Disponible : 0;
            resultados[i] = new ResultadoLineaCarga
            {
                CodigoProducto = lineas[i].CodigoProducto,
                CantidadSolicitada = lineas[i].Cantidad,
                CantidadReservada = lineas[i].Cantidad,
                CantidadDisponible = disponible,
            };
        }
        return new RespuestaReservaCarga { IdPedido = reserva.IdPedido, Aceptada = true, Lineas = resultados };
    }

    private ResultadoLineaCarga[] EvaluarDisponibilidad(LineaSolicitadaCarga?[] lineas, out bool alcanza, out string? motivo)
    {
        var resultados = new ResultadoLineaCarga[lineas.Length];
        var faltantes = new ListaEnlazada<string>();
        for (int i = 0; i < lineas.Length; i++)
        {
            string codigo = lineas[i]!.CodigoProducto!.Trim().ToUpperInvariant();
            int solicitada = lineas[i]!.Cantidad;
            int disponible = _repositorio.IntentarObtenerItem(codigo, out ItemInventario? item) ? item.Disponible : 0;
            resultados[i] = new ResultadoLineaCarga
            {
                CodigoProducto = codigo,
                CantidadSolicitada = solicitada,
                CantidadReservada = 0,
                CantidadDisponible = disponible,
            };

            if (item is null)
            {
                faltantes.AgregarAlFinal($"{codigo} no se vende en {CodigoSede}");
            }
            else if (disponible < solicitada)
            {
                faltantes.AgregarAlFinal($"{codigo}: se pidieron {solicitada}, hay {disponible}");
            }
        }

        alcanza = faltantes.EstaVacia;
        motivo = alcanza ? null : $"Stock insuficiente en {CodigoSede} ({string.Join("; ", faltantes.ToArray())}).";
        return resultados;
    }

    private static string? ValidarSolicitud(string idPedido, string sedeCoordinadora, LineaSolicitadaCarga?[]? lineas)
    {
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            return "falta el Id del pedido";
        }
        if (string.IsNullOrWhiteSpace(sedeCoordinadora))
        {
            return "falta la sede coordinadora";
        }
        if (lineas is null || lineas.Length == 0)
        {
            return "no hay líneas para reservar";
        }

        for (int i = 0; i < lineas.Length; i++)
        {
            LineaSolicitadaCarga? linea = lineas[i];
            if (linea is null || string.IsNullOrWhiteSpace(linea.CodigoProducto))
            {
                return $"la línea {i + 1} no indica producto";
            }
            if (linea.Cantidad <= 0)
            {
                return $"la cantidad de {linea.CodigoProducto} debe ser mayor que cero";
            }
            for (int j = 0; j < i; j++)
            {
                if (string.Equals(lineas[j]!.CodigoProducto!.Trim(), linea.CodigoProducto.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return $"el producto {linea.CodigoProducto} aparece más de una vez";
                }
            }
        }
        return null;
    }

    private bool YaProcesado(string? idMensaje)
    {
        if (string.IsNullOrWhiteSpace(idMensaje) || !_repositorio.FueMensajeProcesado(idMensaje))
        {
            return false;
        }
        _logger.LogInformation("Mensaje {IdMensaje} ya procesado: se ignora (idempotencia).", idMensaje);
        return true;
    }

    private void RegistrarProcesado(string? idMensaje)
    {
        if (!string.IsNullOrWhiteSpace(idMensaje))
        {
            _repositorio.RegistrarMensajeProcesado(idMensaje);
        }
    }

    private static RespuestaReservaCarga Rechazo(string idPedido, string motivo, ResultadoLineaCarga[] lineas)
    {
        var resultados = new ResultadoLineaCarga?[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            resultados[i] = lineas[i];
        }
        return new RespuestaReservaCarga { IdPedido = idPedido, Aceptada = false, Motivo = motivo, Lineas = resultados };
    }

    private static string NormalizarPedido(string idPedido)
    {
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            throw new ArgumentException("El Id del pedido es obligatorio.", nameof(idPedido));
        }
        return idPedido.Trim().ToUpperInvariant();
    }

    private static ItemInventario Copiar(ItemInventario item) => new(item.Producto, item.Cantidad, item.CantidadReservada);
}

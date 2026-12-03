using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Messaging.Serializacion;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ConviTEC.Messaging;

/// <summary>
/// <see cref="IBusMensajes"/> sobre RabbitMQ (RabbitMQ.Client 7.x, API asíncrona).
/// <para><b>Topología</b> (todo durable, sobrevive a reinicios del broker):</para>
/// <list type="bullet">
/// <item>Exchange <c>convitec.directo</c> (direct) → cola <c>sede.{CODIGO}</c> con routing key = código: solicitudes dirigidas.</item>
/// <item>Exchange <c>convitec.broadcast</c> (fanout) → cola <c>sede.{CODIGO}.difusion</c> de cada sede: inventarios para todas.</item>
/// <item>Antes de publicar a una sede se declara su cola, así los mensajes la esperan aunque nunca haya arrancado.</item>
/// </list>
/// <para><b>Confiabilidad</b>:</para>
/// <list type="bullet">
/// <item>Mensajes persistentes y confirmaciones del publicador (el broker confirma que recibió cada mensaje).</item>
/// <item>Ack manual DESPUÉS de procesar; prefetch 1 y un solo consumidor a la vez: se procesa en orden de llegada.</item>
/// <item>Mensaje mal formado → se registra y se descarta (nack sin reencolar).</item>
/// <item>Error al procesar → se reencola UNA vez (si ya era reentrega, se descarta y se registra). Las operaciones son
/// idempotentes, así que una reentrega no duplica efectos.</item>
/// <item>Broker caído al arrancar → reintenta cada N segundos sin detener la aplicación. Caída posterior → recuperación
/// automática del cliente (conexión, canales, colas y consumidores); el evento <see cref="Conectado"/> avisa al volver.</item>
/// <item>Publicar sin conexión → <see cref="ComunicacionNoDisponibleException"/>.</item>
/// </list>
/// <para><b>Una sola instancia por sede</b>: si DOS procesos (o computadoras) usan el mismo código de sede, RabbitMQ reparte
/// los mensajes de <c>sede.{CODIGO}</c> entre ambos y cada uno se queda con la mitad (se pierden respuestas de reserva e
/// inventarios). No se usan consumidores exclusivos porque, tras un corte de red, la recuperación automática del cliente
/// podría quedar rechazada mientras el broker aún no cierra la conexión vieja. En su lugar,
/// <see cref="VerificarInstanciaUnicaAsync"/> cuenta los consumidores de las colas propias y avisa en el log, en
/// <see cref="HayOtraInstanciaConectada"/> (que muestra la API y el frontend) y en los scripts de arranque.</para>
/// </summary>
public sealed class BusRabbitMq : IBusMensajes, IAsyncDisposable
{
    private readonly string _codigoSede;
    private readonly OpcionesRabbitMq _opciones;
    private readonly ILogger<BusRabbitMq> _logger;
    private readonly SemaphoreSlim _cerrojoPublicacion = new(1, 1);
    private readonly ArbolAVL<string, bool> _colasDeclaradas = new(); // Protegido por _cerrojoPublicacion.

    private Func<MensajeSede, CancellationToken, Task>? _manejador;
    private IConnection? _conexion;
    private IChannel? _canalConsumo;
    private IChannel? _canalPublicacion;
    private CancellationToken _cancelacionGeneral;
    private int _otraInstancia;   // 1 si alguna cola propia tiene más de un consumidor (Interlocked).

    public BusRabbitMq(string codigoSede, OpcionesRabbitMq opciones, ILogger<BusRabbitMq> logger)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de la sede es obligatorio.", nameof(codigoSede));
        }
        _codigoSede = codigoSede.Trim().ToUpperInvariant();
        _opciones = opciones ?? throw new ArgumentNullException(nameof(opciones));
        _opciones.Validar();
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Se dispara al conectar por primera vez y después de cada reconexión (para resincronizar inventarios).</summary>
    public event Func<Task>? Conectado;

    public bool EstaConectado => _conexion is { IsOpen: true } && _canalPublicacion is { IsOpen: true };

    /// <summary>
    /// true si, en la última verificación, alguna de las colas de esta sede tenía más de un consumidor: otra instancia con
    /// el mismo código de sede está conectada y los mensajes se están repartiendo entre las dos.
    /// </summary>
    public bool HayOtraInstanciaConectada => Volatile.Read(ref _otraInstancia) == 1;

    /// <summary>
    /// Cuenta los consumidores de <c>sede.{CODIGO}</c> y <c>sede.{CODIGO}.difusion</c> (esta instancia aporta uno a cada una).
    /// Más de uno = otra instancia de la misma sede (otro proceso huérfano u otra computadora): se registra una advertencia.
    /// Nunca lanza: sin conexión o ante un error, deja el último valor y devuelve <see cref="HayOtraInstanciaConectada"/>.
    /// </summary>
    public async Task<bool> VerificarInstanciaUnicaAsync(CancellationToken cancelacion = default)
    {
        IChannel? canal = _canalPublicacion;
        if (canal is not { IsOpen: true })
        {
            return HayOtraInstanciaConectada;
        }

        try
        {
            string colaDirecta = OpcionesRabbitMq.ColaDirecta(_codigoSede);
            string colaDifusion = OpcionesRabbitMq.ColaDifusion(_codigoSede);
            uint enDirecta = (await canal.QueueDeclarePassiveAsync(colaDirecta, cancelacion).ConfigureAwait(false)).ConsumerCount;
            uint enDifusion = (await canal.QueueDeclarePassiveAsync(colaDifusion, cancelacion).ConfigureAwait(false)).ConsumerCount;
            bool duplicada = enDirecta > 1 || enDifusion > 1;

            bool eraDuplicada = Interlocked.Exchange(ref _otraInstancia, duplicada ? 1 : 0) == 1;
            if (duplicada && !eraDuplicada)
            {
                _logger.LogWarning(
                    "Hay {Consumidores} consumidores en la cola {Cola} (y {Difusion} en {ColaDifusion}): OTRA INSTANCIA de la sede {Sede} está " +
                    "conectada al mismo broker (otro proceso huérfano u otra computadora con el mismo código). RabbitMQ reparte los mensajes " +
                    "entre las dos y esta sede no recibirá todos. Cierre la otra instancia.",
                    enDirecta, colaDirecta, enDifusion, colaDifusion, _codigoSede);
            }
            else if (!duplicada && eraDuplicada)
            {
                _logger.LogInformation("La otra instancia de la sede {Sede} ya no está conectada: las colas tienen un solo consumidor.", _codigoSede);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug("No se pudo verificar la instancia única de la sede {Sede}: {Error}", _codigoSede, ex.Message);
        }
        return HayOtraInstanciaConectada;
    }

    public void EstablecerManejador(Func<MensajeSede, CancellationToken, Task> manejador)
    {
        _manejador = manejador ?? throw new ArgumentNullException(nameof(manejador));
    }

    /// <summary>
    /// Conecta con reintentos hasta lograrlo o hasta que se cancele <paramref name="cancelacion"/> (apagado de la app).
    /// Nunca lanza por broker caído: registra el problema y vuelve a intentar.
    /// </summary>
    public async Task IniciarAsync(CancellationToken cancelacion)
    {
        _cancelacionGeneral = cancelacion;
        int intento = 0;
        while (!cancelacion.IsCancellationRequested)
        {
            intento++;
            try
            {
                await ConectarAsync(cancelacion).ConfigureAwait(false);
                _logger.LogInformation("Sede {Sede} conectada a RabbitMQ en {Host}:{Puerto}.", _codigoSede, _opciones.Host, _opciones.Puerto);
                await VerificarInstanciaUnicaAsync(cancelacion).ConfigureAwait(false);
                await NotificarConectadoAsync().ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancelacion.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("No se pudo conectar a RabbitMQ en {Host}:{Puerto} (intento {Intento}): {Error}. Reintento en {Segundos} s.",
                    _opciones.Host, _opciones.Puerto, intento, ex.Message, _opciones.SegundosEntreReintentos);
                await CerrarAsync().ConfigureAwait(false);
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_opciones.SegundosEntreReintentos), cancelacion).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public async Task PublicarAsync(MensajeSede mensaje, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        IChannel? canal = _canalPublicacion;
        if (canal is null || !canal.IsOpen || _conexion is not { IsOpen: true })
        {
            throw new ComunicacionNoDisponibleException($"No hay conexión con RabbitMQ ({_opciones.Host}:{_opciones.Puerto}).");
        }

        byte[] cuerpo = SerializadorMensajes.Serializar(mensaje);
        var propiedades = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = mensaje.IdMensaje,
            CorrelationId = mensaje.IdCorrelacion,
            Type = mensaje.Tipo.ToString(),
            AppId = $"convitec-{_codigoSede}",
        };

        await _cerrojoPublicacion.WaitAsync(cancelacion).ConfigureAwait(false);
        try
        {
            if (mensaje.SedeDestino is null)
            {
                await canal.BasicPublishAsync(_opciones.ExchangeDifusion, string.Empty, false, propiedades, cuerpo, cancelacion)
                    .ConfigureAwait(false);
            }
            else
            {
                await AsegurarColaDirectaAsync(canal, mensaje.SedeDestino, cancelacion).ConfigureAwait(false);
                await canal.BasicPublishAsync(_opciones.ExchangeDirecto, mensaje.SedeDestino, false, propiedades, cuerpo, cancelacion)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ComunicacionNoDisponibleException($"No se pudo publicar {mensaje.Tipo}: {ex.Message}", ex);
        }
        finally
        {
            _cerrojoPublicacion.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CerrarAsync().ConfigureAwait(false);
        _cerrojoPublicacion.Dispose();
    }

    // =====================================================================
    // Conexión y topología
    // =====================================================================

    private async Task ConectarAsync(CancellationToken cancelacion)
    {
        var fabrica = new ConnectionFactory
        {
            HostName = _opciones.Host,
            Port = _opciones.Puerto,
            UserName = _opciones.Usuario,
            Password = _opciones.Clave,
            VirtualHost = _opciones.VirtualHost,
            ClientProvidedName = $"convitec-{_codigoSede}",
            AutomaticRecoveryEnabled = true,   // Reconexión automática tras una caída...
            TopologyRecoveryEnabled = true,    // ...incluyendo exchanges, colas, enlaces y consumidores.
            NetworkRecoveryInterval = TimeSpan.FromSeconds(_opciones.SegundosEntreReintentos),
            RequestedHeartbeat = TimeSpan.FromSeconds(30),
        };

        _conexion = await fabrica.CreateConnectionAsync(cancelacion).ConfigureAwait(false);
        _conexion.ConnectionShutdownAsync += AlPerderConexionAsync;
        _conexion.RecoverySucceededAsync += AlRecuperarConexionAsync;

        _canalPublicacion = await _conexion.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancelacion).ConfigureAwait(false);
        _canalConsumo = await _conexion.CreateChannelAsync(cancellationToken: cancelacion).ConfigureAwait(false);

        // Topología (idempotente: declarar algo que ya existe con los mismos parámetros no hace nada).
        await _canalConsumo.ExchangeDeclareAsync(_opciones.ExchangeDirecto, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: cancelacion).ConfigureAwait(false);
        await _canalConsumo.ExchangeDeclareAsync(_opciones.ExchangeDifusion, ExchangeType.Fanout, durable: true, autoDelete: false,
            cancellationToken: cancelacion).ConfigureAwait(false);

        string colaDirecta = OpcionesRabbitMq.ColaDirecta(_codigoSede);
        string colaDifusion = OpcionesRabbitMq.ColaDifusion(_codigoSede);
        await DeclararColaAsync(_canalConsumo, colaDirecta, _opciones.ExchangeDirecto, _codigoSede, cancelacion).ConfigureAwait(false);
        await DeclararColaAsync(_canalConsumo, colaDifusion, _opciones.ExchangeDifusion, string.Empty, cancelacion).ConfigureAwait(false);

        // Un mensaje a la vez: se procesa en orden y no se acumulan mensajes sin ack si la sede se cae.
        await _canalConsumo.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancelacion).ConfigureAwait(false);

        var consumidor = new AsyncEventingBasicConsumer(_canalConsumo);
        consumidor.ReceivedAsync += AlRecibirAsync;
        await _canalConsumo.BasicConsumeAsync(colaDirecta, autoAck: false, consumer: consumidor, cancellationToken: cancelacion)
            .ConfigureAwait(false);
        await _canalConsumo.BasicConsumeAsync(colaDifusion, autoAck: false, consumer: consumidor, cancellationToken: cancelacion)
            .ConfigureAwait(false);
    }

    private static async Task DeclararColaAsync(IChannel canal, string cola, string exchange, string claveEnrutamiento,
        CancellationToken cancelacion)
    {
        await canal.QueueDeclareAsync(cola, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancelacion)
            .ConfigureAwait(false);
        await canal.QueueBindAsync(cola, exchange, claveEnrutamiento, cancellationToken: cancelacion).ConfigureAwait(false);
    }

    /// <summary>Declara (una vez por ejecución) la cola directa de otra sede para que no se pierdan mensajes si está apagada.</summary>
    private async Task AsegurarColaDirectaAsync(IChannel canal, string sede, CancellationToken cancelacion)
    {
        if (_colasDeclaradas.ContieneClave(sede))
        {
            return;
        }
        await DeclararColaAsync(canal, OpcionesRabbitMq.ColaDirecta(sede), _opciones.ExchangeDirecto, sede, cancelacion)
            .ConfigureAwait(false);
        _colasDeclaradas.Insertar(sede, true);
    }

    private async Task CerrarAsync()
    {
        try
        {
            if (_canalConsumo is not null)
            {
                await _canalConsumo.CloseAsync().ConfigureAwait(false);
            }
            if (_canalPublicacion is not null)
            {
                await _canalPublicacion.CloseAsync().ConfigureAwait(false);
            }
            if (_conexion is not null)
            {
                await _conexion.CloseAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Error al cerrar la conexión con RabbitMQ: {Error}", ex.Message);
        }
        finally
        {
            _canalConsumo = null;
            _canalPublicacion = null;
            _conexion = null;
        }
    }

    // =====================================================================
    // Eventos
    // =====================================================================

    private async Task AlRecibirAsync(object remitente, BasicDeliverEventArgs entrega)
    {
        IChannel canal = ((AsyncEventingBasicConsumer)remitente).Channel;

        MensajeSede mensaje;
        try
        {
            mensaje = SerializadorMensajes.Deserializar(entrega.Body.Span);
        }
        catch (MensajeMalFormadoException ex)
        {
            _logger.LogError("Mensaje mal formado descartado: {Error}. Contenido: {Contenido}",
                ex.Message, SerializadorMensajes.Describir(entrega.Body.Span));
            await ResponderAsync(canal, entrega.DeliveryTag, aceptar: false, reencolar: false).ConfigureAwait(false);
            return;
        }

        Func<MensajeSede, CancellationToken, Task>? manejador = _manejador;
        if (manejador is null)
        {
            _logger.LogWarning("Mensaje {Mensaje} recibido sin manejador registrado; se reencola.", mensaje);
            await ResponderAsync(canal, entrega.DeliveryTag, aceptar: false, reencolar: true).ConfigureAwait(false);
            return;
        }

        try
        {
            await manejador(mensaje, _cancelacionGeneral).ConfigureAwait(false);
            await ResponderAsync(canal, entrega.DeliveryTag, aceptar: true, reencolar: false).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            bool reintentar = !entrega.Redelivered;
            string accion = reintentar ? "se reencola una vez" : "ya era reentrega: se descarta";
            if (ex is ErrorPersistenciaException)
            {
                _logger.LogError(ex, "Error de disco al procesar {Mensaje}; {Accion}.", mensaje, accion);
            }
            else
            {
                _logger.LogError(ex, "Error inesperado al procesar {Mensaje}; {Accion}.", mensaje, accion);
            }
            await ResponderAsync(canal, entrega.DeliveryTag, aceptar: false, reencolar: reintentar).ConfigureAwait(false);
        }
    }

    private async Task ResponderAsync(IChannel canal, ulong etiqueta, bool aceptar, bool reencolar)
    {
        try
        {
            if (aceptar)
            {
                await canal.BasicAckAsync(etiqueta, multiple: false).ConfigureAwait(false);
            }
            else
            {
                await canal.BasicNackAsync(etiqueta, multiple: false, requeue: reencolar).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Si el canal se cerró, el broker reentregará el mensaje al reconectar (las operaciones son idempotentes).
            _logger.LogWarning("No se pudo confirmar la entrega {Etiqueta}: {Error}", etiqueta, ex.Message);
        }
    }

    private Task AlPerderConexionAsync(object remitente, ShutdownEventArgs argumentos)
    {
        if (argumentos.Initiator != ShutdownInitiator.Application)
        {
            _logger.LogWarning("Se perdió la conexión con RabbitMQ: {Motivo}. Reintentando automáticamente...", argumentos.ReplyText);
        }
        return Task.CompletedTask;
    }

    private async Task AlRecuperarConexionAsync(object remitente, AsyncEventArgs argumentos)
    {
        _logger.LogInformation("Conexión con RabbitMQ recuperada.");
        await VerificarInstanciaUnicaAsync(_cancelacionGeneral).ConfigureAwait(false);
        await NotificarConectadoAsync().ConfigureAwait(false);
    }

    private async Task NotificarConectadoAsync()
    {
        Func<Task>? manejadores = Conectado;
        if (manejadores is null)
        {
            return;
        }
        try
        {
            await manejadores().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en el aviso de conexión establecida.");
        }
    }
}

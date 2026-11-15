using System;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC.Core.Mensajeria;

/// <summary>
/// Canal de comunicación entre sedes. Core solo conoce esta interfaz: en producción la implementa RabbitMQ
/// (ConviTEC.Messaging) y en las pruebas un bus simulado en memoria.
/// </summary>
public interface IBusMensajes
{
    /// <summary>Indica si hay conexión con el broker en este momento.</summary>
    bool EstaConectado { get; }

    /// <summary>
    /// Registra la función que procesa cada mensaje recibido (dirigido a esta sede o difundido a todas).
    /// Si el manejador lanza una excepción, el bus decide si reintentar o descartar el mensaje.
    /// </summary>
    void EstablecerManejador(Func<MensajeSede, CancellationToken, Task> manejador);

    /// <summary>
    /// Publica un mensaje: dirigido si <see cref="MensajeSede.SedeDestino"/> tiene valor, difusión si es null.
    /// Lanza <see cref="ComunicacionNoDisponibleException"/> si no hay conexión con el broker.
    /// </summary>
    Task PublicarAsync(MensajeSede mensaje, CancellationToken cancelacion = default);
}

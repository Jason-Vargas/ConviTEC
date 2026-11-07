using System;
using ConviTEC.Core.Mensajeria.Cargas;

namespace ConviTEC.Core.Mensajeria;

/// <summary>
/// Sobre (envelope) de todo mensaje entre sedes:
/// Tipo, IdMensaje, IdCorrelacion, SedeOrigen, SedeDestino, Timestamp y Payload (<see cref="Carga"/>).
/// <list type="bullet">
/// <item><see cref="SedeDestino"/> null = difusión a todas (exchange fanout); con valor = mensaje dirigido (exchange direct).</item>
/// <item><see cref="IdCorrelacion"/>: en una respuesta, el IdMensaje de la solicitud que responde.</item>
/// <item><see cref="IdMensaje"/>: único por mensaje; permite descartar duplicados (idempotencia).</item>
/// </list>
/// </summary>
public sealed class MensajeSede
{
    public MensajeSede(TipoMensaje tipo, string idMensaje, string? idCorrelacion, string sedeOrigen, string? sedeDestino,
        DateTime timestampUtc, CargaMensaje carga)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de mensaje desconocido.");
        }
        if (string.IsNullOrWhiteSpace(idMensaje))
        {
            throw new ArgumentException("El mensaje debe tener IdMensaje.", nameof(idMensaje));
        }
        if (string.IsNullOrWhiteSpace(sedeOrigen))
        {
            throw new ArgumentException("El mensaje debe indicar la sede de origen.", nameof(sedeOrigen));
        }
        ArgumentNullException.ThrowIfNull(carga);
        if (carga.ObtenerTipo() != tipo)
        {
            throw new ArgumentException($"La carga {carga.GetType().Name} no corresponde al tipo de mensaje {tipo}.", nameof(carga));
        }

        Tipo = tipo;
        IdMensaje = idMensaje.Trim();
        IdCorrelacion = string.IsNullOrWhiteSpace(idCorrelacion) ? null : idCorrelacion.Trim();
        SedeOrigen = sedeOrigen.Trim().ToUpperInvariant();
        SedeDestino = string.IsNullOrWhiteSpace(sedeDestino) ? null : sedeDestino.Trim().ToUpperInvariant();
        Timestamp = timestampUtc;
        Carga = carga;
    }

    public TipoMensaje Tipo { get; }

    public string IdMensaje { get; }

    public string? IdCorrelacion { get; }

    public string SedeOrigen { get; }

    /// <summary>Sede destinataria; null si es una difusión.</summary>
    public string? SedeDestino { get; }

    /// <summary>Momento de creación en UTC (reloj de la sede de origen).</summary>
    public DateTime Timestamp { get; }

    public CargaMensaje Carga { get; }

    public bool EsDifusion => SedeDestino is null;

    /// <summary>Crea un mensaje nuevo con Id único y marca de tiempo actual; el tipo se toma de la carga.</summary>
    public static MensajeSede Crear(string sedeOrigen, string? sedeDestino, CargaMensaje carga, string? idCorrelacion = null)
    {
        ArgumentNullException.ThrowIfNull(carga);
        return new MensajeSede(carga.ObtenerTipo(), Guid.NewGuid().ToString("N"), idCorrelacion, sedeOrigen, sedeDestino,
            DateTime.UtcNow, carga);
    }

    /// <summary>Devuelve la carga con su tipo concreto; lanza InvalidOperationException si no coincide.</summary>
    public T ObtenerCarga<T>() where T : CargaMensaje =>
        Carga as T ?? throw new InvalidOperationException($"El mensaje {IdMensaje} ({Tipo}) no contiene una carga {typeof(T).Name}.");

    public override string ToString() => $"{Tipo} {IdMensaje} {SedeOrigen}→{SedeDestino ?? "todas"}";
}

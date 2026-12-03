using System;
using System.Text;
using System.Text.Json;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;

namespace ConviTEC.Messaging.Serializacion;

/// <summary>
/// Convierte <see cref="MensajeSede"/> ⇄ JSON (UTF-8). Formato del cuerpo:
/// <code>
/// { "tipo": "SolicitudReserva", "idMensaje": "...", "idCorrelacion": null, "sedeOrigen": "SJO",
///   "sedeDestino": "LIM", "timestamp": "2026-11-07T15:00:00Z", "payload": { ... } }
/// </code>
/// El payload se interpreta según "tipo". Cualquier problema produce <see cref="MensajeMalFormadoException"/>.
/// </summary>
public static class SerializadorMensajes
{
    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private sealed class SobreDto
    {
        public string? Tipo { get; set; }
        public string? IdMensaje { get; set; }
        public string? IdCorrelacion { get; set; }
        public string? SedeOrigen { get; set; }
        public string? SedeDestino { get; set; }
        public DateTime Timestamp { get; set; }
        public JsonElement Payload { get; set; }
    }

    public static byte[] Serializar(MensajeSede mensaje)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        var sobre = new SobreDto
        {
            Tipo = mensaje.Tipo.ToString(),
            IdMensaje = mensaje.IdMensaje,
            IdCorrelacion = mensaje.IdCorrelacion,
            SedeOrigen = mensaje.SedeOrigen,
            SedeDestino = mensaje.SedeDestino,
            Timestamp = mensaje.Timestamp,
            Payload = JsonSerializer.SerializeToElement(mensaje.Carga, mensaje.Carga.GetType(), Opciones),
        };
        return JsonSerializer.SerializeToUtf8Bytes(sobre, Opciones);
    }

    public static MensajeSede Deserializar(ReadOnlySpan<byte> cuerpo)
    {
        if (cuerpo.IsEmpty)
        {
            throw new MensajeMalFormadoException("El mensaje está vacío.");
        }

        SobreDto? sobre;
        try
        {
            sobre = JsonSerializer.Deserialize<SobreDto>(cuerpo, Opciones);
        }
        catch (JsonException ex)
        {
            throw new MensajeMalFormadoException($"JSON inválido: {ex.Message}", ex);
        }

        if (sobre is null)
        {
            throw new MensajeMalFormadoException("El mensaje es null.");
        }
        if (!Enum.TryParse(sobre.Tipo, ignoreCase: true, out TipoMensaje tipo) || !Enum.IsDefined(tipo))
        {
            throw new MensajeMalFormadoException($"Tipo de mensaje desconocido: '{sobre.Tipo}'.");
        }
        if (sobre.Payload.ValueKind != JsonValueKind.Object)
        {
            throw new MensajeMalFormadoException($"El mensaje {tipo} no trae un payload (objeto JSON).");
        }

        CargaMensaje carga = DeserializarCarga(tipo, sobre.Payload);
        try
        {
            return new MensajeSede(tipo, sobre.IdMensaje!, sobre.IdCorrelacion, sobre.SedeOrigen!, sobre.SedeDestino,
                sobre.Timestamp, carga);
        }
        catch (ArgumentException ex)
        {
            throw new MensajeMalFormadoException($"Sobre inválido: {ex.Message}", ex);
        }
    }

    /// <summary>Texto legible del cuerpo (para el log de mensajes descartados), recortado.</summary>
    public static string Describir(ReadOnlySpan<byte> cuerpo, int maximoCaracteres = 300)
    {
        string texto;
        try
        {
            texto = Encoding.UTF8.GetString(cuerpo);
        }
        catch (ArgumentException)
        {
            return $"({cuerpo.Length} bytes no UTF-8)";
        }
        return texto.Length <= maximoCaracteres ? texto : texto.Substring(0, maximoCaracteres) + "…";
    }

    private static CargaMensaje DeserializarCarga(TipoMensaje tipo, JsonElement payload)
    {
        try
        {
            CargaMensaje? carga = tipo switch
            {
                TipoMensaje.SolicitudReserva => payload.Deserialize<SolicitudReservaCarga>(Opciones),
                TipoMensaje.RespuestaReserva => payload.Deserialize<RespuestaReservaCarga>(Opciones),
                TipoMensaje.ConfirmarReserva => payload.Deserialize<ConfirmarReservaCarga>(Opciones),
                TipoMensaje.LiberarReserva => payload.Deserialize<LiberarReservaCarga>(Opciones),
                TipoMensaje.ActualizacionInventario => payload.Deserialize<ActualizacionInventarioCarga>(Opciones),
                TipoMensaje.SolicitudSincronizacion => payload.Deserialize<SolicitudSincronizacionCarga>(Opciones),
                TipoMensaje.ActualizacionEstadisticas => payload.Deserialize<ActualizacionEstadisticasCarga>(Opciones),
                _ => null,
            };
            return carga ?? throw new MensajeMalFormadoException($"Payload vacío para {tipo}.");
        }
        catch (JsonException ex)
        {
            throw new MensajeMalFormadoException($"Payload inválido para {tipo}: {ex.Message}", ex);
        }
    }
}

using System.Text.Encodings.Web;
using System.Text.Json;

namespace ConviTEC.Persistence.Json;

/// <summary>Configuración única de System.Text.Json para todos los archivos de ConviTEC.</summary>
internal static class OpcionesJson
{
    public static readonly JsonSerializerOptions Predeterminadas = new()
    {
        WriteIndented = true,                                // Archivos legibles para revisión manual.
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,   // "codigoProducto", "cantidadReservada"...
        PropertyNameCaseInsensitive = true,                  // Tolera archivos editados a mano.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Conserva tildes y ñ sin escapar (á).
    };
}

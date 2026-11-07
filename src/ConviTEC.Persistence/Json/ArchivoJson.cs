using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ConviTEC.Core.Persistencia;

namespace ConviTEC.Persistence.Json;

/// <summary>Resultado posible al leer un archivo JSON.</summary>
internal enum EstadoLectura
{
    Correcto,
    NoExiste,
    Vacio,
    Corrupto,
}

/// <summary>Resultado de <see cref="ArchivoJson.Leer{T}"/>: estado, contenido (si es correcto) y detalle del problema.</summary>
internal readonly struct ResultadoLectura<T> where T : class
{
    public ResultadoLectura(EstadoLectura estado, T? contenido, string detalle)
    {
        Estado = estado;
        Contenido = contenido;
        Detalle = detalle;
    }

    public EstadoLectura Estado { get; }

    public T? Contenido { get; }

    public string Detalle { get; }
}

/// <summary>
/// Lectura tolerante y escritura segura de archivos JSON.
/// </summary>
internal static class ArchivoJson
{
    /// <summary>
    /// Lee y deserializa un archivo. Nunca lanza por contenido inválido: lo informa como Vacio o Corrupto.
    /// Solo lanza <see cref="ErrorPersistenciaException"/> si el archivo existe pero no se puede leer (permisos, bloqueo).
    /// </summary>
    public static ResultadoLectura<T> Leer<T>(string ruta) where T : class
    {
        if (!File.Exists(ruta))
        {
            return new ResultadoLectura<T>(EstadoLectura.NoExiste, null, "el archivo no existe");
        }

        string texto;
        try
        {
            texto = File.ReadAllText(ruta, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ErrorPersistenciaException($"No se pudo leer el archivo '{ruta}': {ex.Message}", ex);
        }

        if (string.IsNullOrWhiteSpace(texto))
        {
            return new ResultadoLectura<T>(EstadoLectura.Vacio, null, "el archivo está vacío");
        }

        try
        {
            T? contenido = JsonSerializer.Deserialize<T>(texto, OpcionesJson.Predeterminadas);
            return contenido is null
                ? new ResultadoLectura<T>(EstadoLectura.Corrupto, null, "el contenido es null")
                : new ResultadoLectura<T>(EstadoLectura.Correcto, contenido, string.Empty);
        }
        catch (JsonException ex)
        {
            return new ResultadoLectura<T>(EstadoLectura.Corrupto, null, $"JSON inválido: {ex.Message}");
        }
    }

    /// <summary>
    /// Escritura segura: serializa a "archivo.tmp", fuerza el vaciado a disco y luego lo renombra sobre el
    /// archivo definitivo. Si el proceso se interrumpe a mitad, el archivo original queda intacto.
    /// </summary>
    public static void EscribirAtomico<T>(string ruta, T contenido)
    {
        string temporal = ruta + ".tmp";
        try
        {
            string? directorio = Path.GetDirectoryName(ruta);
            if (!string.IsNullOrEmpty(directorio))
            {
                Directory.CreateDirectory(directorio);
            }

            using (var flujo = new FileStream(temporal, FileMode.Create, FileAccess.Write, FileShare.None,
                       bufferSize: 4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(flujo, contenido, OpcionesJson.Predeterminadas);
                flujo.Flush(flushToDisk: true);
            }

            File.Move(temporal, ruta, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            IntentarBorrar(temporal);
            throw new ErrorPersistenciaException($"No se pudo guardar el archivo '{ruta}': {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Renombra un archivo dañado a "archivo.corrupto-AAAAMMDD-HHMMSSfff" para conservarlo como evidencia.
    /// Devuelve la ruta del respaldo, o null si no se pudo respaldar.
    /// </summary>
    public static string? MoverARespaldo(string ruta, string etiqueta)
    {
        string destino = RutaRespaldo(ruta, etiqueta);
        try
        {
            File.Move(ruta, destino, overwrite: false);
            return destino;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Copia un archivo a "archivo.etiqueta-AAAAMMDD-HHMMSSfff" sin modificar el original. Devuelve la ruta o null.</summary>
    public static string? CopiarARespaldo(string ruta, string etiqueta)
    {
        string destino = RutaRespaldo(ruta, etiqueta);
        try
        {
            File.Copy(ruta, destino, overwrite: false);
            return destino;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string RutaRespaldo(string ruta, string etiqueta)
    {
        string marca = DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
        return $"{ruta}.{etiqueta}-{marca}";
    }

    private static void IntentarBorrar(string ruta)
    {
        try
        {
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Mejor esfuerzo: un .tmp huérfano se sobrescribe en la siguiente escritura.
        }
    }
}

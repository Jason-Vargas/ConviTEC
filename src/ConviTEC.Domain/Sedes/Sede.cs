using System;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Sedes;

/// <summary>
/// Sede de la cadena. Las sedes son configurables (se leen de data/grafo.json), nunca se quedan fijas en el código.
/// Dos sedes son iguales si tienen el mismo código.
/// </summary>
public sealed class Sede : IEquatable<Sede>
{
    /// <param name="ubicacion">Ubicación descriptiva opcional (p. ej. "Liberia, Guanacaste"); vacía = sin ubicación.</param>
    /// <param name="latitud">Latitud aproximada en grados decimales (−90 a 90). Va junto con <paramref name="longitud"/>.</param>
    /// <param name="longitud">Longitud aproximada en grados decimales (−180 a 180). Va junto con <paramref name="latitud"/>.</param>
    public Sede(string codigo, string nombre, string ubicacionNodo, string? ubicacion = null, double? latitud = null, double? longitud = null)
    {
        Codigo = Validacion.Codigo(codigo, nameof(codigo), "Código de la sede");
        Nombre = Validacion.TextoRequerido(nombre, nameof(nombre), "Nombre de la sede");
        UbicacionNodo = Validacion.TextoRequerido(ubicacionNodo, nameof(ubicacionNodo), "Nodo del grafo de la sede");

        string? errorCoordenadas = ValidarCoordenadas(latitud, longitud);
        if (errorCoordenadas is not null)
        {
            throw new ArgumentException(errorCoordenadas, nameof(latitud));
        }
        Ubicacion = string.IsNullOrWhiteSpace(ubicacion) ? null : ubicacion.Trim();
        Latitud = latitud;
        Longitud = longitud;
    }

    /// <summary>
    /// Revisa un par opcional de coordenadas: ambas o ninguna, números finitos, latitud entre −90 y 90 y longitud entre
    /// −180 y 180. Devuelve null si son válidas (o si no hay) y, si no, el motivo en español.
    /// </summary>
    public static string? ValidarCoordenadas(double? latitud, double? longitud)
    {
        if (latitud is null && longitud is null)
        {
            return null;
        }
        if (latitud is null || longitud is null)
        {
            return "Las coordenadas deben indicar latitud y longitud juntas (se recibió solo una).";
        }
        if (double.IsNaN(latitud.Value) || double.IsInfinity(latitud.Value) || latitud.Value < -90 || latitud.Value > 90)
        {
            return $"La latitud {latitud.Value} no es válida: debe estar entre -90 y 90 grados.";
        }
        if (double.IsNaN(longitud.Value) || double.IsInfinity(longitud.Value) || longitud.Value < -180 || longitud.Value > 180)
        {
            return $"La longitud {longitud.Value} no es válida: debe estar entre -180 y 180 grados.";
        }
        return null;
    }

    /// <summary>Código corto y único (p. ej. "SJO"), en mayúsculas.</summary>
    public string Codigo { get; }

    public string Nombre { get; }

    /// <summary>Nombre del vértice del grafo donde se ubica la sede.</summary>
    public string UbicacionNodo { get; }

    /// <summary>Ubicación descriptiva (provincia o ciudad), si se configuró. Solo informativa: no afecta a las rutas.</summary>
    public string? Ubicacion { get; }

    /// <summary>Latitud aproximada en grados decimales, si se configuró. Solo informativa.</summary>
    public double? Latitud { get; }

    /// <summary>Longitud aproximada en grados decimales, si se configuró. Solo informativa.</summary>
    public double? Longitud { get; }

    public bool Equals(Sede? otra) => otra is not null && string.Equals(Codigo, otra.Codigo, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as Sede);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Codigo);

    public override string ToString() => $"{Codigo} - {Nombre}";
}

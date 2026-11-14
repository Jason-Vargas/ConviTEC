using System;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Sedes;

/// <summary>
/// Sede de la cadena. Las sedes son configurables (se leen de data/grafo.json), nunca se quedan fijas en el código.
/// Dos sedes son iguales si tienen el mismo código.
/// </summary>
public sealed class Sede : IEquatable<Sede>
{
    public Sede(string codigo, string nombre, string ubicacionNodo)
    {
        Codigo = Validacion.Codigo(codigo, nameof(codigo), "Código de la sede");
        Nombre = Validacion.TextoRequerido(nombre, nameof(nombre), "Nombre de la sede");
        UbicacionNodo = Validacion.TextoRequerido(ubicacionNodo, nameof(ubicacionNodo), "Nodo del grafo de la sede");
    }

    /// <summary>Código corto y único (p. ej. "SJO"), en mayúsculas.</summary>
    public string Codigo { get; }

    public string Nombre { get; }

    /// <summary>Nombre del vértice del grafo donde se ubica la sede.</summary>
    public string UbicacionNodo { get; }

    public bool Equals(Sede? otra) => otra is not null && string.Equals(Codigo, otra.Codigo, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as Sede);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Codigo);

    public override string ToString() => $"{Codigo} - {Nombre}";
}

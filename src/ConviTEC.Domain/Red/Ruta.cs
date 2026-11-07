using System;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Red;

/// <summary>
/// Ruta (arista no dirigida) de la red de distribución entre dos vértices, con su tiempo de viaje.
/// Inmutable. Valida: Id y extremos no vacíos, extremos distintos y tiempo mayor que cero.
/// </summary>
public sealed class Ruta
{
    public Ruta(string id, string origen, string destino, int tiempoMinutos)
    {
        Id = Validacion.Codigo(id, nameof(id), "Id de la ruta");
        Origen = Validacion.TextoRequerido(origen, nameof(origen), $"Origen de la ruta {Id}");
        Destino = Validacion.TextoRequerido(destino, nameof(destino), $"Destino de la ruta {Id}");

        if (string.Equals(Origen, Destino, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"La ruta {Id} une '{Origen}' consigo mismo; el origen y el destino deben ser distintos.",
                nameof(destino));
        }

        // Un tiempo 0 o negativo no tiene sentido físico y rompería la suposición de Dijkstra (pesos no negativos).
        TiempoMinutos = Validacion.EnteroPositivo(tiempoMinutos, nameof(tiempoMinutos), $"Tiempo de la ruta {Id}");
    }

    /// <summary>Identificador único de la ruta (p. ej. "R01").</summary>
    public string Id { get; }

    public string Origen { get; }

    public string Destino { get; }

    /// <summary>Tiempo de viaje en minutos (&gt; 0). Es el peso de la arista.</summary>
    public int TiempoMinutos { get; }

    public override string ToString() => $"{Id}: {Origen} - {Destino} ({TiempoMinutos} min)";
}

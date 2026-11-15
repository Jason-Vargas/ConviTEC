using System;

namespace ConviTEC.Core.Red;

/// <summary>
/// Resultado EXPLÍCITO de buscar el camino más corto entre dos vértices.
/// Si el destino es inalcanzable no se lanza excepción: <see cref="EsAlcanzable"/> es false,
/// <see cref="TiempoMinutos"/> es null y <see cref="Nodos"/> está vacío.
/// </summary>
public sealed class CaminoMasCorto
{
    private readonly string[] _nodos;

    private CaminoMasCorto(string origen, string destino, bool esAlcanzable, int? tiempoMinutos, string[] nodos)
    {
        Origen = origen;
        Destino = destino;
        EsAlcanzable = esAlcanzable;
        TiempoMinutos = tiempoMinutos;
        _nodos = nodos;
    }

    public string Origen { get; }

    public string Destino { get; }

    public bool EsAlcanzable { get; }

    /// <summary>Tiempo total del camino en minutos; null si el destino es inalcanzable.</summary>
    public int? TiempoMinutos { get; }

    /// <summary>Copia de los vértices del camino, de origen a destino (incluye los intermedios).</summary>
    public string[] Nodos
    {
        get
        {
            var copia = new string[_nodos.Length];
            for (int i = 0; i < _nodos.Length; i++)
            {
                copia[i] = _nodos[i];
            }
            return copia;
        }
    }

    /// <summary>Cantidad de rutas recorridas (0 si origen = destino o si es inalcanzable).</summary>
    public int CantidadTramos => _nodos.Length > 0 ? _nodos.Length - 1 : 0;

    internal static CaminoMasCorto Alcanzable(string origen, string destino, int tiempoMinutos, string[] nodos) =>
        new(origen, destino, true, tiempoMinutos, nodos);

    internal static CaminoMasCorto Inalcanzable(string origen, string destino) =>
        new(origen, destino, false, null, Array.Empty<string>());

    public override string ToString() => EsAlcanzable
        ? $"{string.Join(" → ", _nodos)} ({TiempoMinutos} min)"
        : $"{Origen} → {Destino}: inalcanzable";
}

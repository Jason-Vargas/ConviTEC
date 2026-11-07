namespace ConviTEC.Core.Entregas;

/// <summary>
/// Resultado completo del planificador: paradas en orden de visita, tiempo total y pedidos que no se
/// pudieron incluir. Un recorrido sin paradas es válido (no había pendientes o ninguno era alcanzable).
/// </summary>
public sealed class RecorridoEntregas
{
    private readonly ParadaEntrega[] _paradas;
    private readonly PedidoNoEntregable[] _noEntregables;

    internal RecorridoEntregas(string ubicacionInicial, ParadaEntrega[] paradas, PedidoNoEntregable[] noEntregables)
    {
        UbicacionInicial = ubicacionInicial;
        _paradas = paradas;
        _noEntregables = noEntregables;
    }

    /// <summary>Vértice de salida (normalmente la sede).</summary>
    public string UbicacionInicial { get; }

    /// <summary>Último destino visitado; si no hay paradas, la ubicación inicial.</summary>
    public string UbicacionFinal => _paradas.Length == 0 ? UbicacionInicial : _paradas[_paradas.Length - 1].Destino;

    /// <summary>Suma de todos los tramos (= tiempo acumulado de la última parada).</summary>
    public int TiempoTotalMinutos => _paradas.Length == 0 ? 0 : _paradas[_paradas.Length - 1].TiempoAcumuladoMinutos;

    public int CantidadParadas => _paradas.Length;

    public bool EstaVacio => _paradas.Length == 0;

    /// <summary>Total de pedidos que se entregan en el recorrido.</summary>
    public int CantidadPedidosEntregados
    {
        get
        {
            int total = 0;
            foreach (ParadaEntrega parada in _paradas)
            {
                total += parada.CantidadPedidos;
            }
            return total;
        }
    }

    /// <summary>Copia de las paradas en orden de visita.</summary>
    public ParadaEntrega[] ObtenerParadas() => Copiar(_paradas);

    /// <summary>Copia de los pedidos que quedaron fuera (destino desconocido o inalcanzable).</summary>
    public PedidoNoEntregable[] ObtenerNoEntregables() => Copiar(_noEntregables);

    private static T[] Copiar<T>(T[] origen)
    {
        var copia = new T[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = origen[i];
        }
        return copia;
    }
}

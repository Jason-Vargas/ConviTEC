namespace ConviTEC.Core.Entregas;

/// <summary>Resultado del modo paso a paso.</summary>
public enum EstadoSiguienteEntrega
{
    /// <summary>Hay una parada siguiente (ver <see cref="SiguienteEntrega.Parada"/>).</summary>
    HayEntrega,

    /// <summary>No se recibió ningún pedido pendiente.</summary>
    SinPendientes,

    /// <summary>Hay pendientes, pero ninguno tiene un destino válido y alcanzable.</summary>
    SinDestinosAlcanzables,
}

/// <summary>
/// Resultado explícito de <see cref="PlanificadorEntregas.CalcularSiguienteEntrega"/>: la próxima parada
/// (si existe) y los pedidos descartados por destino desconocido o inalcanzable.
/// </summary>
public sealed class SiguienteEntrega
{
    private readonly PedidoNoEntregable[] _noEntregables;

    internal SiguienteEntrega(EstadoSiguienteEntrega estado, ParadaEntrega? parada, PedidoNoEntregable[] noEntregables)
    {
        Estado = estado;
        Parada = parada;
        _noEntregables = noEntregables;
    }

    public EstadoSiguienteEntrega Estado { get; }

    public bool HayEntrega => Estado == EstadoSiguienteEntrega.HayEntrega;

    /// <summary>La próxima parada; null si <see cref="HayEntrega"/> es false.</summary>
    public ParadaEntrega? Parada { get; }

    public PedidoNoEntregable[] ObtenerNoEntregables()
    {
        var copia = new PedidoNoEntregable[_noEntregables.Length];
        for (int i = 0; i < _noEntregables.Length; i++)
        {
            copia[i] = _noEntregables[i];
        }
        return copia;
    }
}

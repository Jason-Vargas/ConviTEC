using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Rendimiento de un pedido entregado: colones facturados por cada minuto de traslado. Inmutable.
/// <para>
/// Si el tiempo de traslado es 0 (entrega en la misma ubicación de la sede) el cociente no está definido:
/// <see cref="ColonesPorMinuto"/> es null y <see cref="SinTraslado"/> es true. Ver <see cref="ServicioEstadisticas.ObtenerPeoresPedidos"/>.
/// </para>
/// </summary>
public sealed class RendimientoPedido
{
    public RendimientoPedido(Pedido pedido, decimal monto, double tiempoTrasladoMinutos, decimal? colonesPorMinuto)
    {
        Pedido = pedido;
        Monto = monto;
        TiempoTrasladoMinutos = tiempoTrasladoMinutos;
        ColonesPorMinuto = colonesPorMinuto;
    }

    public Pedido Pedido { get; }

    public string IdPedido => Pedido.Id;

    /// <summary>Monto total del pedido (₡).</summary>
    public decimal Monto { get; }

    /// <summary>Minutos del tramo con que se entregó el pedido.</summary>
    public double TiempoTrasladoMinutos { get; }

    /// <summary>Monto / tiempo de traslado (₡/min); null si el tiempo es 0.</summary>
    public decimal? ColonesPorMinuto { get; }

    /// <summary>Entregado sin traslado (tiempo 0): no se puede medir su rendimiento.</summary>
    public bool SinTraslado => ColonesPorMinuto is null;

    public override string ToString() => SinTraslado
        ? $"{IdPedido}: ₡{Monto:N2} sin traslado"
        : $"{IdPedido}: ₡{Monto:N2} / {TiempoTrasladoMinutos} min = ₡{ColonesPorMinuto:N2}/min";
}

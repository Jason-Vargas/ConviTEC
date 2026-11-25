using System;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Rendimiento (₡/min de traslado) de un pedido entregado de cualquier sede de la cadena. Si el tiempo es 0 el cociente
/// no está definido: <see cref="ColonesPorMinuto"/> es null y <see cref="SinTraslado"/> es true. Inmutable.
/// </summary>
public sealed class RendimientoPedidoGlobal
{
    public RendimientoPedidoGlobal(string codigoSede, PedidoEntregadoSede pedido)
    {
        CodigoSede = codigoSede;
        Pedido = pedido;
        ColonesPorMinuto = pedido.TiempoTrasladoMinutos == 0 ? null : pedido.Monto / (decimal)pedido.TiempoTrasladoMinutos;
    }

    /// <summary>Sede que recibió y entregó el pedido.</summary>
    public string CodigoSede { get; }

    public PedidoEntregadoSede Pedido { get; }

    public string IdPedido => Pedido.IdPedido;

    public decimal Monto => Pedido.Monto;

    public double TiempoTrasladoMinutos => Pedido.TiempoTrasladoMinutos;

    /// <summary>Monto / tiempo de traslado (₡/min); null si el tiempo es 0.</summary>
    public decimal? ColonesPorMinuto { get; }

    public bool SinTraslado => ColonesPorMinuto is null;
}

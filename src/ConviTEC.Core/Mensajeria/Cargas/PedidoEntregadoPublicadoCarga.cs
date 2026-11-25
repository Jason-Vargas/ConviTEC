using System;

namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Un pedido entregado de la sede que publica sus estadísticas (lo necesario para medir su rendimiento).</summary>
public sealed class PedidoEntregadoPublicadoCarga
{
    public string? IdPedido { get; set; }

    public string? Destino { get; set; }

    public DateTime FechaCreacion { get; set; }

    public DateTime FechaEntrega { get; set; }

    /// <summary>Monto total del pedido (₡).</summary>
    public decimal Monto { get; set; }

    /// <summary>Minutos del tramo con que se entregó (0 = entrega en la propia sede).</summary>
    public double TiempoTrasladoMinutos { get; set; }
}

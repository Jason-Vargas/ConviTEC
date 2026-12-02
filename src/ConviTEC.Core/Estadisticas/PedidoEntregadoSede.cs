using System;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Pedido entregado de una sede, con lo necesario para calcular su rendimiento (₡/min). Inmutable y validado:
/// como los datos de otras sedes llegan por mensajes, un registro inválido lanza <see cref="ArgumentException"/>
/// para que quien lo recibe lo omita sin descartar el resto.
/// </summary>
public sealed class PedidoEntregadoSede
{
    public PedidoEntregadoSede(string idPedido, string destino, DateTime fechaCreacion, DateTime fechaEntrega,
        decimal monto, double tiempoTrasladoMinutos)
    {
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            throw new ArgumentException("El pedido debe tener Id.", nameof(idPedido));
        }
        if (string.IsNullOrWhiteSpace(destino))
        {
            throw new ArgumentException($"El pedido {idPedido} no tiene destino.", nameof(destino));
        }
        if (monto < 0)
        {
            throw new ArgumentException($"El pedido {idPedido} tiene un monto negativo ({monto}).", nameof(monto));
        }
        if (double.IsNaN(tiempoTrasladoMinutos) || double.IsInfinity(tiempoTrasladoMinutos) || tiempoTrasladoMinutos < 0)
        {
            throw new ArgumentException($"El pedido {idPedido} tiene un tiempo de traslado inválido ({tiempoTrasladoMinutos}).",
                nameof(tiempoTrasladoMinutos));
        }

        IdPedido = idPedido.Trim().ToUpperInvariant();
        Destino = destino.Trim();
        FechaCreacion = fechaCreacion;
        FechaEntrega = fechaEntrega;
        Monto = monto;
        TiempoTrasladoMinutos = tiempoTrasladoMinutos;
    }

    public string IdPedido { get; }

    public string Destino { get; }

    public DateTime FechaCreacion { get; }

    public DateTime FechaEntrega { get; }

    public decimal Monto { get; }

    /// <summary>Minutos del tramo; 0 si se entregó sin traslado.</summary>
    public double TiempoTrasladoMinutos { get; }
}

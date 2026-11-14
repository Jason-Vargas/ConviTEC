using System;

namespace ConviTEC.Domain.Inventarios;

/// <summary>
/// Se lanza al intentar reservar más unidades de las disponibles de un producto.
/// </summary>
public sealed class StockInsuficienteException : InvalidOperationException
{
    public StockInsuficienteException(string codigoProducto, int cantidadSolicitada, int cantidadDisponible)
        : base($"Stock insuficiente del producto '{codigoProducto}': se solicitaron {cantidadSolicitada} " +
               $"unidades y solo hay {cantidadDisponible} disponibles.")
    {
        CodigoProducto = codigoProducto;
        CantidadSolicitada = cantidadSolicitada;
        CantidadDisponible = cantidadDisponible;
    }

    public string CodigoProducto { get; }

    public int CantidadSolicitada { get; }

    public int CantidadDisponible { get; }
}

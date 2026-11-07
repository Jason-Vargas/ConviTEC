using System;

namespace ConviTEC.Domain.Pedidos;

/// <summary>
/// Se lanza al intentar una operación que el estado actual del pedido no permite
/// (p. ej. entregar un pedido cancelado o agregar líneas a un pedido confirmado).
/// </summary>
public sealed class TransicionEstadoInvalidaException : InvalidOperationException
{
    public TransicionEstadoInvalidaException(string idPedido, EstadoPedido estadoActual, string operacion)
        : base($"No se puede {operacion} el pedido '{idPedido}' porque está en estado {estadoActual}.")
    {
        IdPedido = idPedido;
        EstadoActual = estadoActual;
        Operacion = operacion;
    }

    public string IdPedido { get; }

    public EstadoPedido EstadoActual { get; }

    public string Operacion { get; }
}

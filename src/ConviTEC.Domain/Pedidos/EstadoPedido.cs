namespace ConviTEC.Domain.Pedidos;

/// <summary>
/// Estados del ciclo de vida de un pedido.
/// <code>
/// Reservando ──Confirmar──► PendienteEntrega ──MarcarEntregado──► Entregado
///     │                           │
///     └──────Cancelar─────────────┴──────────────────────────────► Cancelado
/// </code>
/// Entregado y Cancelado son estados finales.
/// </summary>
public enum EstadoPedido
{
    /// <summary>Se están reservando existencias en las sedes participantes.</summary>
    Reservando,

    /// <summary>Confirmado: todas las reservas se lograron y el pedido espera ser entregado.</summary>
    PendienteEntrega,

    /// <summary>Entregado en el destino; genera la venta.</summary>
    Entregado,

    /// <summary>Cancelado o rechazado (ver MotivoRechazo).</summary>
    Cancelado,
}

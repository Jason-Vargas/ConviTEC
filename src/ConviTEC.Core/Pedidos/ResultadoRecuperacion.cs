namespace ConviTEC.Core.Pedidos;

/// <summary>Qué hizo <see cref="ServicioPedidos.RecuperarAsync"/> al (re)conectar la sede.</summary>
public sealed class ResultadoRecuperacion
{
    internal ResultadoRecuperacion(int pedidosCancelados, int confirmacionesReenviadas)
    {
        PedidosCancelados = pedidosCancelados;
        ConfirmacionesReenviadas = confirmacionesReenviadas;
    }

    /// <summary>Pedidos que quedaron a medio reservar (p. ej. por un reinicio) y se cancelaron liberando sus reservas.</summary>
    public int PedidosCancelados { get; }

    /// <summary>Pedidos PendienteEntrega a cuyas sedes se reenvió ConfirmarReserva (idempotente).</summary>
    public int ConfirmacionesReenviadas { get; }
}

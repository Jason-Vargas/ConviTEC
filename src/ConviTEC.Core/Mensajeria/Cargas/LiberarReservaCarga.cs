namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Fase 2 (aborto): devolver a disponible lo reservado para el pedido.</summary>
public sealed class LiberarReservaCarga : CargaMensaje
{
    public string? IdPedido { get; set; }

    public string? Motivo { get; set; }

    public override TipoMensaje ObtenerTipo() => TipoMensaje.LiberarReserva;
}

namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Fase 2 (éxito): descontar definitivamente lo reservado para el pedido.</summary>
public sealed class ConfirmarReservaCarga : CargaMensaje
{
    public string? IdPedido { get; set; }

    public override TipoMensaje ObtenerTipo() => TipoMensaje.ConfirmarReserva;
}

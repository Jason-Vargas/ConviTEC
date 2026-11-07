using System;

namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Fase 1: pedir a la sede dueña que aparte unidades para un pedido. Todo o nada por sede.</summary>
public sealed class SolicitudReservaCarga : CargaMensaje
{
    public string? IdPedido { get; set; }

    public LineaSolicitadaCarga?[] Lineas { get; set; } = Array.Empty<LineaSolicitadaCarga?>();

    public override TipoMensaje ObtenerTipo() => TipoMensaje.SolicitudReserva;
}

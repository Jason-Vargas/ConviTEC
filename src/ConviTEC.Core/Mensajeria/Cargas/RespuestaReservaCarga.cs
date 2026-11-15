using System;

namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Respuesta de la sede dueña a una <see cref="SolicitudReservaCarga"/>.</summary>
public sealed class RespuestaReservaCarga : CargaMensaje
{
    public string? IdPedido { get; set; }

    public bool Aceptada { get; set; }

    /// <summary>Explicación del rechazo (null si se aceptó).</summary>
    public string? Motivo { get; set; }

    public ResultadoLineaCarga?[] Lineas { get; set; } = Array.Empty<ResultadoLineaCarga?>();

    public override TipoMensaje ObtenerTipo() => TipoMensaje.RespuestaReserva;
}

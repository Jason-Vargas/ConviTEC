namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Resultado de una línea en la respuesta de reserva.</summary>
public sealed class ResultadoLineaCarga
{
    public string? CodigoProducto { get; set; }

    public int CantidadSolicitada { get; set; }

    /// <summary>Unidades efectivamente apartadas (0 si la solicitud se rechazó).</summary>
    public int CantidadReservada { get; set; }

    /// <summary>Unidades disponibles en la sede al momento de responder (ayuda a explicar un rechazo).</summary>
    public int CantidadDisponible { get; set; }
}

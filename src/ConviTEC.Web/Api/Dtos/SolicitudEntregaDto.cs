namespace ConviTEC.Web.Api.Dtos;

/// <summary>
/// Cuerpo (opcional) de POST /api/entregas/entregar-siguiente para continuar un recorrido paso a paso:
/// ubicación donde quedó el repartidor y minutos acumulados. Sin cuerpo, parte de la sede con 0 minutos.
/// </summary>
public sealed class SolicitudEntregaDto
{
    public string? Desde { get; set; }

    public int? TiempoAcumulado { get; set; }

    /// <summary>
    /// Salida programada (p. ej. "2026-12-03T11:00"). Vacía = la próxima a partir de ahora. En el paso a paso, el cliente
    /// reenvía la salida que le devolvió el primer paso para que todas las paradas pertenezcan al mismo recorrido.
    /// </summary>
    public string? Salida { get; set; }
}

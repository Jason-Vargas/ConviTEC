namespace ConviTEC.Web.Api.Dtos;

/// <summary>
/// Cuerpo (opcional) de POST /api/entregas/entregar-siguiente para continuar un recorrido paso a paso:
/// ubicación donde quedó el repartidor y minutos acumulados. Sin cuerpo, parte de la sede con 0 minutos.
/// </summary>
public sealed class SolicitudEntregaDto
{
    public string? Desde { get; set; }

    public int? TiempoAcumulado { get; set; }
}

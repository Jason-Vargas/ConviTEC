namespace ConviTEC.Web.Api.Dtos;

/// <summary>Ruta no dirigida entre dos vértices.</summary>
public sealed record AristaDto(string Id, string Origen, string Destino, int TiempoMinutos);

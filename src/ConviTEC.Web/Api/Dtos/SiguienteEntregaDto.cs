using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Próxima parada calculada sin entregar nada (GET /api/entregas/siguiente).</summary>
public sealed record SiguienteEntregaDto(string Estado, string Desde, int TiempoAcumuladoPrevio, ParadaDto? Parada, NoEntregableDto[] NoEntregables, string Mensaje, DateTime Salida, int PendientesPosteriores);

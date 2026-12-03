using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Recorrido completo planificado sin entregar nada (GET /api/entregas/plan).</summary>
public sealed record PlanRecorridoDto(string UbicacionInicial, string UbicacionFinal, int TiempoTotalMinutos, ParadaDto[] Paradas, NoEntregableDto[] NoEntregables, DateTime Salida, int PendientesPosteriores);

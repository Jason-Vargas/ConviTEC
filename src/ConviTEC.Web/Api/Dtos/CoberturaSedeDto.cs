using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Si hay datos de una sede en las estadísticas globales y cuándo llegaron (null para la sede local).</summary>
public sealed record CoberturaSedeDto(string Codigo, string Nombre, bool EsLocal, bool TieneDatos, DateTime? FechaActualizacion);

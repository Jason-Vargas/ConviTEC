namespace ConviTEC.Web.Api.Dtos;

/// <summary>
/// Ingresos de toda la cadena (GET /api/estadisticas/global/ingresos-por-producto). NotaCobertura está vacía si hay datos de
/// todas las sedes; si no, dice de cuáles falta ("Sin datos de: LIB").
/// </summary>
public sealed record IngresosGlobalesDto(decimal IngresosTotales, bool HayVentas, IngresoProductoGlobalDto[] Productos,
    CoberturaSedeDto[] Cobertura, string NotaCobertura);

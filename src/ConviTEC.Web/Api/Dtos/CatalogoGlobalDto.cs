using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Catálogo global (GET /api/catalogo/global). Sedes = columnas de la tabla, en el mismo orden que PorSede.</summary>
public sealed record CatalogoGlobalDto(DateTime Generado, SedeDto[] Sedes, ProductoGlobalDto[] Productos);

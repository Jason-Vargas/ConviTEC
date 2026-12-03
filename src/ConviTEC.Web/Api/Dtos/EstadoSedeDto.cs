using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Una sede de la red vista desde esta instancia: si se tienen datos de su inventario y si es alcanzable.</summary>
public sealed record EstadoSedeDto(string Codigo, string Nombre, string Nodo, bool EsLocal, bool Alcanzable, bool TieneDatos, int Productos, DateTime? Actualizado, string? Ubicacion = null, double? Latitud = null, double? Longitud = null);

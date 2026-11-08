namespace ConviTEC.Web.Api.Dtos;

/// <summary>Producto del catálogo global con una entrada por cada sede de la red.</summary>
public sealed record ProductoGlobalDto(string Codigo, string Nombre, string Categoria, decimal Precio, int TotalDisponible, DisponibilidadSedeDto[] PorSede);

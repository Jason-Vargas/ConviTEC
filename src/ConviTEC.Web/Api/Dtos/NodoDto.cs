namespace ConviTEC.Web.Api.Dtos;

/// <summary>Vértice de la red. Alcanzable = conectado con la sede local.</summary>
public sealed record NodoDto(string Nombre, bool EsSede, string? CodigoSede, string? NombreSede, bool EsSedeLocal, bool Alcanzable);

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Cuerpo de toda respuesta de error de la API.</summary>
public sealed record ErrorDto(int Estado, string Error, string[] Detalles);

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Historial de ventas (GET /api/ventas).</summary>
public sealed record HistorialVentasDto(decimal IngresosTotales, int CantidadVentas, VentaDto[] Ventas);

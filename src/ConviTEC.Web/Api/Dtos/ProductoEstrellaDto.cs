namespace ConviTEC.Web.Api.Dtos;

/// <summary>Producto estrella (GET /api/estadisticas/producto-estrella). Productos tiene varios si hay empate.</summary>
public sealed record ProductoEstrellaDto(bool HayVentas, bool HayEmpate, decimal IngresosMaximos, IngresoProductoDto[] Productos, string Mensaje);

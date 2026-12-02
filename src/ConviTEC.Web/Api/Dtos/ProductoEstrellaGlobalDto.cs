namespace ConviTEC.Web.Api.Dtos;

/// <summary>Producto estrella de la cadena (GET /api/estadisticas/global/producto-estrella). Productos tiene varios si hay empate.</summary>
public sealed record ProductoEstrellaGlobalDto(bool HayVentas, bool HayEmpate, decimal IngresosMaximos, IngresoProductoGlobalDto[] Productos,
    string Mensaje, CoberturaSedeDto[] Cobertura, string NotaCobertura);

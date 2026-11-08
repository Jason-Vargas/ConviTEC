namespace ConviTEC.Web.Api.Dtos;

/// <summary>Cuerpo de POST /api/pedidos: destino (vértice de la red) y líneas solicitadas.</summary>
public sealed class SolicitudPedidoDto
{
    public string? Destino { get; set; }

    public LineaSolicitudDto[]? Lineas { get; set; }
}

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Pedido pendiente que no se puede entregar desde la ubicación actual.</summary>
public sealed record NoEntregableDto(string IdPedido, string Destino, string Motivo, string Detalle);

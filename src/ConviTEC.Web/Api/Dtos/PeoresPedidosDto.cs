namespace ConviTEC.Web.Api.Dtos;

/// <summary>Peores pedidos por rendimiento (GET /api/estadisticas/peores-pedidos?n=5).</summary>
public sealed record PeoresPedidosDto(int Solicitados, int TotalEvaluados, RendimientoPedidoDto[] Peores, RendimientoPedidoDto[] SinTraslado, string Nota);

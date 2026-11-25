namespace ConviTEC.Web.Api.Dtos;

/// <summary>Peores pedidos de la cadena por rendimiento (GET /api/estadisticas/global/peores-pedidos?n=5).</summary>
public sealed record PeoresPedidosGlobalesDto(int Solicitados, int TotalEvaluados, RendimientoPedidoGlobalDto[] Peores,
    RendimientoPedidoGlobalDto[] SinTraslado, string Nota, CoberturaSedeDto[] Cobertura, string NotaCobertura);

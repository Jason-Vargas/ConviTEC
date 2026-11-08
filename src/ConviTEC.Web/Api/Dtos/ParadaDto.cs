namespace ConviTEC.Web.Api.Dtos;

/// <summary>Parada de un recorrido de entregas: camino desde la parada anterior y pedidos que se entregan.</summary>
public sealed record ParadaDto(int Numero, string Origen, string Destino, int TiempoTramoMinutos, int TiempoAcumuladoMinutos, string[] Camino, PedidoDto[] Pedidos);

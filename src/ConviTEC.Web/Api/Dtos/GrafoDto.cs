namespace ConviTEC.Web.Api.Dtos;

/// <summary>Red de distribución para dibujar (GET /api/grafo).</summary>
public sealed record GrafoDto(string SedeLocal, string NodoLocal, NodoDto[] Nodos, AristaDto[] Aristas);

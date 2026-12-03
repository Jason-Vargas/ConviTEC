using System;
using ConviTEC.Core.Mensajeria.Cargas;

namespace ConviTEC.Persistence.Dtos;

/// <summary>
/// Instantánea de estadísticas de una sede remota. Los registros usan el mismo formato que el mensaje
/// (<see cref="IngresoProductoPublicadoCarga"/> y <see cref="PedidoEntregadoPublicadoCarga"/>, solo arreglos T[]),
/// así el archivo y el mensaje se validan con las mismas reglas.
/// </summary>
internal sealed class EstadisticasSedeDto
{
    public string? CodigoSede { get; set; }
    public DateTime FechaActualizacion { get; set; }
    public IngresoProductoPublicadoCarga?[]? Ingresos { get; set; }
    public PedidoEntregadoPublicadoCarga?[]? Pedidos { get; set; }
}

/// <summary>Contenido de data/{sede}/estadisticas_global.json (lo que esta sede sabe de las estadísticas de las demás).</summary>
internal sealed class ArchivoEstadisticasGlobalesDto
{
    public string? Sede { get; set; }
    public EstadisticasSedeDto?[]? Estadisticas { get; set; }
}

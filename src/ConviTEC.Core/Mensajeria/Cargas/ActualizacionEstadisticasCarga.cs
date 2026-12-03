using System;

namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>
/// Estadísticas COMPLETAS de la sede que publica (instantánea, no un delta), igual que
/// <see cref="ActualizacionInventarioCarga"/>: quien la recibe reemplaza su copia de esa sede, así una
/// actualización perdida se corrige sola con la siguiente. Es la ÚNICA forma en que una sede conoce las ventas de otra.
/// </summary>
public sealed class ActualizacionEstadisticasCarga : CargaMensaje
{
    /// <summary>Ingresos por producto de la sede.</summary>
    public IngresoProductoPublicadoCarga?[] IngresosPorProducto { get; set; } = Array.Empty<IngresoProductoPublicadoCarga?>();

    /// <summary>Pedidos entregados de la sede (los que ella recibió).</summary>
    public PedidoEntregadoPublicadoCarga?[] PedidosEntregados { get; set; } = Array.Empty<PedidoEntregadoPublicadoCarga?>();

    public override TipoMensaje ObtenerTipo() => TipoMensaje.ActualizacionEstadisticas;
}

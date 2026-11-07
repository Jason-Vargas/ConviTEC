using System;

namespace ConviTEC.Persistence.Dtos;

internal sealed class LineaVentaDto
{
    public string? CodigoProducto { get; set; }
    public string? NombreProducto { get; set; }
    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
}

internal sealed class VentaDto
{
    public string? IdPedido { get; set; }
    public string? CodigoSede { get; set; }
    public DateTime Fecha { get; set; }
    public LineaVentaDto?[]? Lineas { get; set; }

    /// <summary>Informativo (se recalcula desde las líneas al cargar).</summary>
    public decimal MontoTotal { get; set; }
}

/// <summary>Contenido de data/{sede}/ventas.json.</summary>
internal sealed class ArchivoVentasDto
{
    public string? Sede { get; set; }
    public VentaDto?[]? Ventas { get; set; }
}

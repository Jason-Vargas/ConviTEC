using System;

namespace ConviTEC.Persistence.Dtos;

internal sealed class LineaPedidoDto
{
    public string? CodigoProducto { get; set; }
    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public string? SedeOrigen { get; set; }
}

internal sealed class PedidoDto
{
    public string? Id { get; set; }
    public DateTime FechaCreacion { get; set; }

    /// <summary>Nombre del estado (texto) para poder validar registro por registro sin invalidar todo el archivo.</summary>
    public string? Estado { get; set; }

    public string? SedeReceptora { get; set; }
    public string? DestinoEntrega { get; set; }
    public LineaPedidoDto?[]? Detalle { get; set; }

    /// <summary>Informativo (se recalcula desde el detalle al cargar).</summary>
    public string[]? SedesParticipantes { get; set; }

    /// <summary>Informativo (se recalcula desde el detalle al cargar).</summary>
    public decimal MontoTotal { get; set; }

    public string? MotivoRechazo { get; set; }
    public double? TiempoTrasladoMinutos { get; set; }
    public DateTime? FechaEntrega { get; set; }
}

/// <summary>Contenido de data/{sede}/pedidos.json.</summary>
internal sealed class ArchivoPedidosDto
{
    public string? Sede { get; set; }

    /// <summary>Último consecutivo usado para generar Ids de pedidos de esta sede.</summary>
    public int UltimoConsecutivo { get; set; }

    public PedidoDto?[]? Pedidos { get; set; }
}

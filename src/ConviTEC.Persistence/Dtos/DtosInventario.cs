using System;

namespace ConviTEC.Persistence.Dtos;

// DTOs de inventario.json y piezas compartidas. Solo arreglos T[] (regla 1).
// Las propiedades son anulables porque reflejan lo que venga en el archivo; la validación
// real la hacen los constructores del dominio al reconstruir.

internal sealed class ProductoDto
{
    public string? Codigo { get; set; }
    public string? Nombre { get; set; }
    public string? Descripcion { get; set; }
    public string? Categoria { get; set; }
    public decimal Precio { get; set; }
}

internal sealed class ItemInventarioDto
{
    public ProductoDto? Producto { get; set; }
    public int Cantidad { get; set; }
    public int CantidadReservada { get; set; }
}

internal sealed class LineaReservaDto
{
    public string? CodigoProducto { get; set; }
    public int Cantidad { get; set; }
}

internal sealed class ReservaDto
{
    public string? IdPedido { get; set; }
    public string? SedeCoordinadora { get; set; }
    public string? Estado { get; set; }
    public LineaReservaDto?[]? Lineas { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime FechaActualizacion { get; set; }
    public string? Motivo { get; set; }
}

/// <summary>
/// Contenido de data/{sede}/inventario.json: existencias + reservas + Ids de mensajes ya procesados.
/// Van juntos para que cada operación de reserva sea una sola escritura atómica.
/// (Archivos anteriores sin "reservas" ni "mensajesProcesados" se cargan como listas vacías.)
/// </summary>
internal sealed class ArchivoInventarioDto
{
    public string? Sede { get; set; }
    public ItemInventarioDto?[]? Items { get; set; }
    public ReservaDto?[]? Reservas { get; set; }
    public string?[]? MensajesProcesados { get; set; }
}

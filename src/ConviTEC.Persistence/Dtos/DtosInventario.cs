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

/// <summary>Contenido de data/{sede}/inventario.json.</summary>
internal sealed class ArchivoInventarioDto
{
    public string? Sede { get; set; }
    public ItemInventarioDto?[]? Items { get; set; }
}

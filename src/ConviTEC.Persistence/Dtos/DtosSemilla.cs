namespace ConviTEC.Persistence.Dtos;

/// <summary>Contenido de data/seed/catalogo.json.</summary>
internal sealed class CatalogoSemillaDto
{
    public ProductoDto?[]? Productos { get; set; }
}

internal sealed class ExistenciaSemillaDto
{
    public string? CodigoProducto { get; set; }
    public int Cantidad { get; set; }
}

/// <summary>Contenido de data/seed/inventarios/inventario-{SEDE}.json.</summary>
internal sealed class InventarioSemillaDto
{
    public string? Sede { get; set; }
    public ExistenciaSemillaDto?[]? Existencias { get; set; }
}

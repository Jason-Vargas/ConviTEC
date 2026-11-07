using System;

namespace ConviTEC.Persistence.Dtos;

internal sealed class ExistenciaRemotaDto
{
    public ProductoDto? Producto { get; set; }
    public int CantidadDisponible { get; set; }
}

internal sealed class InventarioRemotoDto
{
    public string? CodigoSede { get; set; }
    public DateTime FechaActualizacion { get; set; }
    public ExistenciaRemotaDto?[]? Existencias { get; set; }
}

/// <summary>Contenido de data/{sede}/inventario_global.json (lo que esta sede sabe de las demás).</summary>
internal sealed class ArchivoInventarioGlobalDto
{
    public string? Sede { get; set; }
    public InventarioRemotoDto?[]? Inventarios { get; set; }
}

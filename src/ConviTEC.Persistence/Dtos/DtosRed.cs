namespace ConviTEC.Persistence.Dtos;

internal sealed class RutaDto
{
    public string? Id { get; set; }
    public string? Origen { get; set; }
    public string? Destino { get; set; }

    /// <summary>Minutos de viaje (el archivo usa la clave "tiempo").</summary>
    public int Tiempo { get; set; }
}

internal sealed class SedeDto
{
    public string? Codigo { get; set; }
    public string? Nombre { get; set; }
    public string? UbicacionNodo { get; set; }

    /// <summary>Ubicación descriptiva opcional (provincia o ciudad).</summary>
    public string? Ubicacion { get; set; }

    /// <summary>Coordenadas aproximadas opcionales (grados decimales); van juntas.</summary>
    public double? Latitud { get; set; }
    public double? Longitud { get; set; }
}

/// <summary>Contenido de data/grafo.json.</summary>
internal sealed class ArchivoRedDto
{
    public string? Descripcion { get; set; }
    public SedeDto?[]? Sedes { get; set; }
    public RutaDto?[]? Rutas { get; set; }
}

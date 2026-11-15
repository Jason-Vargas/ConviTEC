using System;

namespace ConviTEC.Core.Inventario;

/// <summary>Disponibilidad de un producto en una sede, según lo que sabe la sede local.</summary>
public sealed class DisponibilidadSede
{
    internal DisponibilidadSede(string codigoSede, string nombreSede, int disponible, bool esLocal, bool tieneDatos,
        DateTime? fechaActualizacion)
    {
        CodigoSede = codigoSede;
        NombreSede = nombreSede;
        Disponible = disponible;
        EsLocal = esLocal;
        TieneDatos = tieneDatos;
        FechaActualizacion = fechaActualizacion;
    }

    public string CodigoSede { get; }

    public string NombreSede { get; }

    /// <summary>Unidades disponibles (0 si la sede no tiene el producto o no se tienen datos de ella).</summary>
    public int Disponible { get; }

    /// <summary>true para la propia sede (dato exacto); false para las demás (copia sincronizada por mensajes).</summary>
    public bool EsLocal { get; }

    /// <summary>false si todavía no se recibió ninguna ActualizacionInventario de esa sede (p. ej. está apagada).</summary>
    public bool TieneDatos { get; }

    /// <summary>Momento del último reporte de esa sede (null para la local o si no hay datos).</summary>
    public DateTime? FechaActualizacion { get; }
}

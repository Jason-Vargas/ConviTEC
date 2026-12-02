using System;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Qué tan al día está la información de una sede dentro de las estadísticas globales. Permite al usuario saber si falta
/// alguna sede (p. ej. una apagada que nunca envió sus datos). Inmutable.
/// </summary>
public sealed class CoberturaSede
{
    public CoberturaSede(string codigoSede, string nombreSede, bool esLocal, bool tieneDatos, DateTime? fechaActualizacion)
    {
        CodigoSede = codigoSede;
        NombreSede = nombreSede;
        EsLocal = esLocal;
        TieneDatos = tieneDatos;
        FechaActualizacion = fechaActualizacion;
    }

    public string CodigoSede { get; }

    public string NombreSede { get; }

    /// <summary>Es la sede que ejecuta esta instancia (sus datos siempre están al día).</summary>
    public bool EsLocal { get; }

    /// <summary>Se recibió al menos una instantánea de la sede (aunque no tenga ventas).</summary>
    public bool TieneDatos { get; }

    /// <summary>Fecha (UTC) de la última instantánea recibida; null si no hay datos o es la sede local.</summary>
    public DateTime? FechaActualizacion { get; }
}

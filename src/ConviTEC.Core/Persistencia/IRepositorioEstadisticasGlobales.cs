using System.Diagnostics.CodeAnalysis;
using ConviTEC.Core.Estadisticas;

namespace ConviTEC.Core.Persistencia;

/// <summary>
/// Copias locales de las estadísticas de las OTRAS sedes (lo que esta sede sabe de las demás por mensajes).
/// Equivale a <c>inventario_global.json</c> pero para ventas y pedidos entregados. Las implementaciones deben ser
/// seguras ante llamadas concurrentes y persistir cada cambio de inmediato (<see cref="ErrorPersistenciaException"/> si falla).
/// </summary>
public interface IRepositorioEstadisticasGlobales
{
    /// <summary>Código de la sede dueña de este almacenamiento (nunca se guarda como remota).</summary>
    string CodigoSede { get; }

    /// <summary>Problemas al cargar (archivo corrupto respaldado, registros omitidos...). Vacío si todo cargó bien.</summary>
    string[] ObtenerAdvertenciasCarga();

    /// <summary>Inserta o reemplaza la instantánea de otra sede. Lanza ArgumentException si es la propia sede.</summary>
    void ActualizarEstadisticasRemotas(EstadisticasSede estadisticas);

    bool IntentarObtenerEstadisticasRemotas(string codigoSede, [MaybeNullWhen(false)] out EstadisticasSede estadisticas);

    /// <summary>Instantáneas conocidas, ordenadas por código de sede.</summary>
    EstadisticasSede[] ObtenerEstadisticasRemotas();
}

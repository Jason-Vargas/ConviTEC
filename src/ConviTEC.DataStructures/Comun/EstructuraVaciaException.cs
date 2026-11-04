using System;

namespace ConviTEC.DataStructures.Comun;

/// <summary>
/// Se lanza al intentar consultar o extraer un elemento de una estructura vacía
/// (p. ej. Desencolar una cola vacía o ExtraerMinimo de un montículo vacío).
/// </summary>
public sealed class EstructuraVaciaException : InvalidOperationException
{
    public EstructuraVaciaException(string nombreEstructura)
        : base($"La estructura '{nombreEstructura}' está vacía; no hay elementos para la operación solicitada.")
    {
        NombreEstructura = nombreEstructura;
    }

    /// <summary>Nombre de la estructura que estaba vacía.</summary>
    public string NombreEstructura { get; }
}

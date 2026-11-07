using System;

namespace ConviTEC.DataStructures.Comun;

/// <summary>
/// Se lanza al intentar insertar una clave que ya existe en una estructura de claves únicas (p. ej. ArbolAVL).
/// </summary>
public sealed class ClaveDuplicadaException : ArgumentException
{
    public ClaveDuplicadaException(object clave)
        : base($"Ya existe un elemento con la clave '{clave}'. Use Actualizar o InsertarOActualizar para modificarlo.")
    {
        Clave = clave;
    }

    /// <summary>Clave que provocó el conflicto.</summary>
    public object Clave { get; }
}

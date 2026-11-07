using System;

namespace ConviTEC.Core.Persistencia;

/// <summary>
/// Error al leer o escribir el almacenamiento local de la sede (disco lleno, permisos, archivo bloqueado...).
/// Definida en Core para que los servicios puedan manejarla sin depender de la implementación concreta.
/// </summary>
public sealed class ErrorPersistenciaException : Exception
{
    public ErrorPersistenciaException(string mensaje, Exception? causa = null) : base(mensaje, causa)
    {
    }
}

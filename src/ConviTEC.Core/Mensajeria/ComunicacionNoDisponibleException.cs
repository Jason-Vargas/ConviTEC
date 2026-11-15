using System;

namespace ConviTEC.Core.Mensajeria;

/// <summary>No se pudo publicar un mensaje porque el broker no está disponible (RabbitMQ caído, red, etc.).</summary>
public sealed class ComunicacionNoDisponibleException : Exception
{
    public ComunicacionNoDisponibleException(string mensaje, Exception? causa = null) : base(mensaje, causa)
    {
    }
}

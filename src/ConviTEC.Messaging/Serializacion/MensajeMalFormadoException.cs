using System;

namespace ConviTEC.Messaging.Serializacion;

/// <summary>El cuerpo recibido no es un mensaje ConviTEC válido (JSON roto, campos faltantes, tipo desconocido...).</summary>
public sealed class MensajeMalFormadoException : Exception
{
    public MensajeMalFormadoException(string mensaje, Exception? causa = null) : base(mensaje, causa)
    {
    }
}

using System;

namespace ConviTEC.Core.Red;

/// <summary>
/// La configuración de la red (data/grafo.json) no existe o no se puede interpretar.
/// Sin red la sede no puede validar destinos ni planificar entregas, por eso este error sí detiene el arranque.
/// </summary>
public sealed class ConfiguracionRedInvalidaException : Exception
{
    public ConfiguracionRedInvalidaException(string mensaje, Exception? causa = null) : base(mensaje, causa)
    {
    }
}

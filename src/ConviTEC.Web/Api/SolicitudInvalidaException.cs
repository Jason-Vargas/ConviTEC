using System;

namespace ConviTEC.Web.Api;

/// <summary>
/// Datos de una solicitud HTTP que no pasan la validación del borde (API). Se responde 400 con TODOS los
/// problemas encontrados en <see cref="Detalles"/>, para que el usuario los corrija de una vez.
/// </summary>
public sealed class SolicitudInvalidaException : Exception
{
    private readonly string[] _detalles;

    public SolicitudInvalidaException(string mensaje, params string[] detalles) : base(mensaje)
    {
        _detalles = detalles ?? Array.Empty<string>();
    }

    public string[] Detalles
    {
        get
        {
            var copia = new string[_detalles.Length];
            for (int i = 0; i < _detalles.Length; i++)
            {
                copia[i] = _detalles[i];
            }
            return copia;
        }
    }
}

using System.Collections.Generic;

namespace ConviTEC.DataStructures.Comun;

/// <summary>
/// Se lanza cuando se busca (o se actualiza) un elemento o una clave que no existe en la estructura.
/// Hereda de KeyNotFoundException (solo la excepción, no se usa ninguna colección nativa).
/// </summary>
public sealed class ElementoNoEncontradoException : KeyNotFoundException
{
    public ElementoNoEncontradoException(string mensaje) : base(mensaje)
    {
    }
}

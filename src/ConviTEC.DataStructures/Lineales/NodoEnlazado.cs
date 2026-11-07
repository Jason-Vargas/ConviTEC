namespace ConviTEC.DataStructures.Lineales;

/// <summary>
/// Nodo simplemente enlazado compartido por ListaEnlazada, Cola y Pila.
/// </summary>
internal sealed class NodoEnlazado<T>
{
    public NodoEnlazado(T valor)
    {
        Valor = valor;
    }

    public T Valor { get; set; }

    public NodoEnlazado<T>? Siguiente { get; set; }
}

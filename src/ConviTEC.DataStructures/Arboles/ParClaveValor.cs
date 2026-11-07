namespace ConviTEC.DataStructures.Arboles;

/// <summary>
/// Par inmutable clave/valor devuelto por los recorridos del <see cref="ArbolAVL{TClave, TValor}"/>.
/// </summary>
public readonly struct ParClaveValor<TClave, TValor>
{
    public ParClaveValor(TClave clave, TValor valor)
    {
        Clave = clave;
        Valor = valor;
    }

    public TClave Clave { get; }

    public TValor Valor { get; }

    public override string ToString() => $"[{Clave}, {Valor}]";
}

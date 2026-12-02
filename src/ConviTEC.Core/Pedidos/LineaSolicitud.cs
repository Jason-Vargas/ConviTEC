namespace ConviTEC.Core.Pedidos;

/// <summary>
/// Lo que pide el cliente: un producto y una cantidad. No valida al construirse, a propósito: viene de la API y
/// <see cref="ServicioPedidos"/> reporta TODOS los errores juntos en lugar de fallar en el primero.
/// </summary>
public sealed class LineaSolicitud
{
    public LineaSolicitud(string? codigoProducto, int cantidad)
    {
        CodigoProducto = codigoProducto;
        Cantidad = cantidad;
    }

    public string? CodigoProducto { get; }

    public int Cantidad { get; }
}

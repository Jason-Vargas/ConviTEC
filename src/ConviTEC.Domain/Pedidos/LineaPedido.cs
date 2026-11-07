using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Pedidos;

/// <summary>
/// Línea de un pedido: cuántas unidades de un producto aporta una sede.
/// Si ninguna sede tiene todo lo solicitado, el mismo producto se parte en varias líneas
/// con distinta <see cref="SedeOrigen"/>. Inmutable.
/// </summary>
public sealed class LineaPedido
{
    public LineaPedido(string codigoProducto, int cantidad, decimal precioUnitario, string sedeOrigen)
    {
        CodigoProducto = Validacion.Codigo(codigoProducto, nameof(codigoProducto), "Código del producto de la línea");
        Cantidad = Validacion.EnteroPositivo(cantidad, nameof(cantidad), "Cantidad de la línea");
        PrecioUnitario = Validacion.MontoNoNegativo(precioUnitario, nameof(precioUnitario), "Precio unitario de la línea");
        SedeOrigen = Validacion.Codigo(sedeOrigen, nameof(sedeOrigen), "Sede de origen de la línea");
    }

    public string CodigoProducto { get; }

    public int Cantidad { get; }

    public decimal PrecioUnitario { get; }

    /// <summary>Código de la sede que aporta estas unidades.</summary>
    public string SedeOrigen { get; }

    public decimal Subtotal => Cantidad * PrecioUnitario;

    public override string ToString() => $"{CodigoProducto} x{Cantidad} desde {SedeOrigen}";
}

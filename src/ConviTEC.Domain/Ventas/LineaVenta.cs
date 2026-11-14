using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Ventas;

/// <summary>Producto vendido dentro de una <see cref="Venta"/>. Inmutable.</summary>
public sealed class LineaVenta
{
    public LineaVenta(string codigoProducto, string nombreProducto, int cantidad, decimal precioUnitario)
    {
        CodigoProducto = Validacion.Codigo(codigoProducto, nameof(codigoProducto), "Código del producto vendido");
        NombreProducto = Validacion.TextoRequerido(nombreProducto, nameof(nombreProducto), "Nombre del producto vendido");
        Cantidad = Validacion.EnteroPositivo(cantidad, nameof(cantidad), "Cantidad vendida");
        PrecioUnitario = Validacion.MontoNoNegativo(precioUnitario, nameof(precioUnitario), "Precio unitario de venta");
    }

    public string CodigoProducto { get; }

    public string NombreProducto { get; }

    public int Cantidad { get; }

    public decimal PrecioUnitario { get; }

    public decimal Subtotal => Cantidad * PrecioUnitario;
}

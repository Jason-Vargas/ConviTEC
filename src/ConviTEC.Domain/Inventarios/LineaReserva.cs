using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Inventarios;

/// <summary>Unidades de un producto apartadas dentro de una <see cref="ReservaInventario"/>. Inmutable.</summary>
public sealed class LineaReserva
{
    public LineaReserva(string codigoProducto, int cantidad)
    {
        CodigoProducto = Validacion.Codigo(codigoProducto, nameof(codigoProducto), "Código del producto reservado");
        Cantidad = Validacion.EnteroPositivo(cantidad, nameof(cantidad), "Cantidad reservada");
    }

    public string CodigoProducto { get; }

    public int Cantidad { get; }

    public override string ToString() => $"{CodigoProducto} x{Cantidad}";
}

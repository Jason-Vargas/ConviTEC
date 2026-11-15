namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Producto y cantidad que la coordinadora pide reservar.</summary>
public sealed class LineaSolicitadaCarga
{
    public string? CodigoProducto { get; set; }

    public int Cantidad { get; set; }
}

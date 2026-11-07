using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Inventarios;

/// <summary>
/// Disponibilidad de un producto en OTRA sede, según el último reporte recibido por mensajería.
/// Incluye el producto completo para conocer nombre y precio aunque la sede local no lo venda.
/// </summary>
public sealed class ExistenciaRemota
{
    public ExistenciaRemota(Producto producto, int cantidadDisponible)
    {
        Producto = Validacion.NoNulo(producto, nameof(producto), "Producto de la existencia remota");
        CantidadDisponible = Validacion.EnteroNoNegativo(cantidadDisponible, nameof(cantidadDisponible), "Cantidad disponible");
    }

    public Producto Producto { get; }

    public string CodigoProducto => Producto.Codigo;

    public int CantidadDisponible { get; }
}

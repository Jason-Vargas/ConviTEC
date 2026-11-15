using ConviTEC.Domain.Catalogo;

namespace ConviTEC.Core.Inventario;

/// <summary>Un producto del catálogo global con su disponibilidad en cada sede de la red.</summary>
public sealed class DisponibilidadProducto
{
    private readonly DisponibilidadSede[] _porSede;

    internal DisponibilidadProducto(Producto producto, DisponibilidadSede[] porSede)
    {
        Producto = producto;
        _porSede = porSede;
        foreach (DisponibilidadSede sede in porSede)
        {
            TotalDisponible += sede.Disponible;
        }
    }

    public Producto Producto { get; }

    /// <summary>Suma de lo disponible en todas las sedes.</summary>
    public int TotalDisponible { get; }

    /// <summary>Una entrada por cada sede de la red (ordenadas por código), aunque no tenga el producto.</summary>
    public DisponibilidadSede[] ObtenerPorSede()
    {
        var copia = new DisponibilidadSede[_porSede.Length];
        for (int i = 0; i < _porSede.Length; i++)
        {
            copia[i] = _porSede[i];
        }
        return copia;
    }

    /// <summary>Disponible en una sede; 0 si no está en la lista.</summary>
    public int DisponibleEn(string codigoSede)
    {
        foreach (DisponibilidadSede sede in _porSede)
        {
            if (sede.CodigoSede == codigoSede)
            {
                return sede.Disponible;
            }
        }
        return 0;
    }
}

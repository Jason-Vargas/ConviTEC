using System;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Ventas;

/// <summary>
/// Venta registrada en una sede al entregarse un pedido. Inmutable.
/// Se identifica por el pedido que la originó (<see cref="IdPedido"/>): una sede registra a lo sumo
/// una venta por pedido.
/// </summary>
public sealed class Venta
{
    private readonly ListaEnlazada<LineaVenta> _lineas = new();

    /// <summary>Crea la venta. Exige al menos una línea.</summary>
    public Venta(string idPedido, string codigoSede, DateTime fecha, LineaVenta[] lineas)
    {
        IdPedido = Validacion.Codigo(idPedido, nameof(idPedido), "Pedido de la venta");
        CodigoSede = Validacion.Codigo(codigoSede, nameof(codigoSede), "Sede de la venta");
        Fecha = fecha;
        Validacion.NoNulo(lineas, nameof(lineas), "Líneas de la venta");
        if (lineas.Length == 0)
        {
            throw new ArgumentException("Una venta debe tener al menos una línea.", nameof(lineas));
        }

        foreach (LineaVenta linea in lineas)
        {
            if (linea is null)
            {
                throw new ArgumentException("La venta contiene una línea nula.", nameof(lineas));
            }
            _lineas.AgregarAlFinal(linea);
        }
    }

    public string IdPedido { get; }

    public string CodigoSede { get; }

    public DateTime Fecha { get; }

    public int CantidadLineas => _lineas.Conteo;

    /// <summary>Suma de los subtotales.</summary>
    public decimal MontoTotal
    {
        get
        {
            decimal total = 0;
            foreach (LineaVenta linea in _lineas)
            {
                total += linea.Subtotal;
            }
            return total;
        }
    }

    /// <summary>Total de unidades vendidas (todas las líneas).</summary>
    public int CantidadArticulos
    {
        get
        {
            int total = 0;
            foreach (LineaVenta linea in _lineas)
            {
                total += linea.Cantidad;
            }
            return total;
        }
    }

    /// <summary>Copia de las líneas de la venta.</summary>
    public LineaVenta[] ObtenerLineas() => _lineas.ToArray();
}

using System;
using ConviTEC.Domain.Ventas;

namespace ConviTEC.Core.Entregas;

/// <summary>Lo que se entregó al ejecutar una parada o un recorrido, con las ventas generadas.</summary>
public sealed class ResultadoEntregas
{
    private readonly ParadaEntrega[] _paradas;
    private readonly Venta[] _ventas;
    private readonly PedidoNoEntregable[] _noEntregables;

    internal ResultadoEntregas(string ubicacionInicial, string ubicacionFinal, ParadaEntrega[] paradas, Venta[] ventas,
        PedidoNoEntregable[] noEntregables)
    {
        UbicacionInicial = ubicacionInicial;
        UbicacionFinal = ubicacionFinal;
        _paradas = paradas;
        _ventas = ventas;
        _noEntregables = noEntregables;
    }

    public string UbicacionInicial { get; }

    /// <summary>Dónde quedó el repartidor: el último destino visitado (o la ubicación inicial si no hubo entregas).</summary>
    public string UbicacionFinal { get; }

    public bool HuboEntregas => _paradas.Length > 0;

    /// <summary>Tiempo acumulado al terminar la última parada (0 si no hubo entregas).</summary>
    public int TiempoTotalMinutos => _paradas.Length == 0 ? 0 : _paradas[_paradas.Length - 1].TiempoAcumuladoMinutos;

    public ParadaEntrega[] ObtenerParadas() => Copiar(_paradas);

    /// <summary>Ventas registradas en la sede receptora (una por pedido entregado).</summary>
    public Venta[] ObtenerVentas() => Copiar(_ventas);

    /// <summary>Pedidos pendientes cuyo destino ya no es alcanzable o no existe (siguen pendientes).</summary>
    public PedidoNoEntregable[] ObtenerNoEntregables() => Copiar(_noEntregables);

    internal static ResultadoEntregas SinEntregas(string ubicacion, PedidoNoEntregable[] noEntregables) =>
        new(ubicacion, ubicacion, Array.Empty<ParadaEntrega>(), Array.Empty<Venta>(), noEntregables);

    private static T[] Copiar<T>(T[] origen)
    {
        var copia = new T[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = origen[i];
        }
        return copia;
    }
}

using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Core.Entregas;

/// <summary>
/// Una visita del recorrido de entregas: se viaja desde <see cref="Origen"/> hasta <see cref="Destino"/>
/// por el camino más corto y se entregan TODOS los pedidos de ese destino (agrupados en una sola visita).
/// </summary>
public sealed class ParadaEntrega
{
    private readonly string[] _camino;
    private readonly Pedido[] _pedidos;

    internal ParadaEntrega(int numero, string origen, string destino, string[] camino, int tiempoTramoMinutos,
        int tiempoAcumuladoMinutos, Pedido[] pedidos)
    {
        Numero = numero;
        Origen = origen;
        Destino = destino;
        _camino = camino;
        TiempoTramoMinutos = tiempoTramoMinutos;
        TiempoAcumuladoMinutos = tiempoAcumuladoMinutos;
        _pedidos = pedidos;
    }

    /// <summary>Posición de la parada en el recorrido (1, 2, 3...).</summary>
    public int Numero { get; }

    /// <summary>Vértice desde el que sale este tramo (la sede o el destino anterior).</summary>
    public string Origen { get; }

    public string Destino { get; }

    /// <summary>Minutos del tramo Origen → Destino.</summary>
    public int TiempoTramoMinutos { get; }

    /// <summary>Minutos desde la salida de la sede hasta llegar a este destino.</summary>
    public int TiempoAcumuladoMinutos { get; }

    public int CantidadPedidos => _pedidos.Length;

    /// <summary>Copia del camino completo del tramo, incluyendo los nodos intermedios.</summary>
    public string[] ObtenerCamino() => Copiar(_camino);

    /// <summary>Copia de los pedidos que se entregan en esta parada.</summary>
    public Pedido[] ObtenerPedidos() => Copiar(_pedidos);

    public override string ToString() =>
        $"#{Numero} {string.Join(" → ", _camino)}: {TiempoTramoMinutos} min (acumulado {TiempoAcumuladoMinutos}), {_pedidos.Length} pedido(s)";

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

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Resultado de <see cref="ServicioEstadisticas.ObtenerPeoresPedidos"/>.
/// <list type="bullet">
/// <item><see cref="ObtenerPeores"/>: hasta N pedidos con traslado, de menor a mayor rendimiento (₡/min).</item>
/// <item><see cref="ObtenerSinTraslado"/>: entregados con tiempo 0. Su rendimiento no está definido, así que
/// no entran al ranking, pero se informan aparte para que no queden ocultos.</item>
/// </list>
/// </summary>
public sealed class ResultadoPeoresPedidos
{
    private readonly RendimientoPedido[] _peores;
    private readonly RendimientoPedido[] _sinTraslado;

    public ResultadoPeoresPedidos(RendimientoPedido[] peores, RendimientoPedido[] sinTraslado, int totalEvaluados)
    {
        _peores = Copiar(peores);
        _sinTraslado = Copiar(sinTraslado);
        TotalEvaluados = totalEvaluados;
    }

    /// <summary>Pedidos entregados CON traslado que se compararon (puede ser mayor que la cantidad devuelta).</summary>
    public int TotalEvaluados { get; }

    /// <summary>No hay ningún pedido entregado con traslado que comparar.</summary>
    public bool EstaVacio => _peores.Length == 0;

    public RendimientoPedido[] ObtenerPeores() => Copiar(_peores);

    public RendimientoPedido[] ObtenerSinTraslado() => Copiar(_sinTraslado);

    private static RendimientoPedido[] Copiar(RendimientoPedido[] origen)
    {
        var copia = new RendimientoPedido[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = origen[i];
        }
        return copia;
    }
}

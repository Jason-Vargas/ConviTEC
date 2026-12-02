namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Peores pedidos de toda la cadena (menor ₡/min primero) con la sede de cada uno. Igual que el resultado local, los
/// entregados con tiempo 0 quedan fuera del ranking y se informan aparte. Incluye la cobertura de sedes.
/// </summary>
public sealed class ResultadoPeoresPedidosGlobales
{
    private readonly RendimientoPedidoGlobal[] _peores;
    private readonly RendimientoPedidoGlobal[] _sinTraslado;
    private readonly CoberturaSede[] _cobertura;

    public ResultadoPeoresPedidosGlobales(RendimientoPedidoGlobal[] peores, RendimientoPedidoGlobal[] sinTraslado,
        int totalEvaluados, CoberturaSede[] cobertura)
    {
        _peores = (RendimientoPedidoGlobal[])peores.Clone();
        _sinTraslado = (RendimientoPedidoGlobal[])sinTraslado.Clone();
        TotalEvaluados = totalEvaluados;
        _cobertura = (CoberturaSede[])cobertura.Clone();
    }

    /// <summary>Pedidos entregados CON traslado que se compararon (puede ser mayor que la cantidad devuelta).</summary>
    public int TotalEvaluados { get; }

    public bool EstaVacio => _peores.Length == 0;

    public RendimientoPedidoGlobal[] ObtenerPeores() => (RendimientoPedidoGlobal[])_peores.Clone();

    public RendimientoPedidoGlobal[] ObtenerSinTraslado() => (RendimientoPedidoGlobal[])_sinTraslado.Clone();

    public CoberturaSede[] ObtenerCobertura() => (CoberturaSede[])_cobertura.Clone();
}

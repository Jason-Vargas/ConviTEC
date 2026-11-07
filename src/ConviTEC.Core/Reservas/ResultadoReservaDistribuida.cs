namespace ConviTEC.Core.Reservas;

/// <summary>
/// Resultado de la fase 1 en todas las sedes. Si <see cref="Exitosa"/> es false, el coordinador ya envió la
/// liberación a las sedes que habían reservado o no respondieron (ver <see cref="Liberacion"/>).
/// </summary>
public sealed class ResultadoReservaDistribuida
{
    private readonly RespuestaSedeReserva[] _respuestas;

    internal ResultadoReservaDistribuida(string idPedido, bool exitosa, string? motivo, RespuestaSedeReserva[] respuestas,
        ResultadoFaseDos? liberacion)
    {
        IdPedido = idPedido;
        Exitosa = exitosa;
        Motivo = motivo;
        _respuestas = respuestas;
        Liberacion = liberacion;
    }

    public string IdPedido { get; }

    /// <summary>true si TODAS las sedes aceptaron: el pedido puede confirmarse.</summary>
    public bool Exitosa { get; }

    /// <summary>Resumen de por qué falló (null si fue exitosa). Sirve como motivo de rechazo del pedido.</summary>
    public string? Motivo { get; }

    /// <summary>Liberaciones enviadas tras el fallo; null si fue exitosa.</summary>
    public ResultadoFaseDos? Liberacion { get; }

    public RespuestaSedeReserva[] ObtenerRespuestas()
    {
        var copia = new RespuestaSedeReserva[_respuestas.Length];
        for (int i = 0; i < _respuestas.Length; i++)
        {
            copia[i] = _respuestas[i];
        }
        return copia;
    }
}

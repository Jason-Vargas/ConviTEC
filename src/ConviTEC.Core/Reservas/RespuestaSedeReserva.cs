using System;
using ConviTEC.Core.Mensajeria.Cargas;

namespace ConviTEC.Core.Reservas;

/// <summary>Cómo terminó la solicitud de reserva a una sede.</summary>
public enum EstadoRespuestaSede
{
    Aceptada,

    /// <summary>La sede respondió que no puede (stock insuficiente, solicitud inválida, pedido ya abortado...).</summary>
    Rechazada,

    /// <summary>No respondió dentro del plazo: se trata como rechazo y se le envía igualmente la liberación.</summary>
    SinRespuesta,

    /// <summary>La solicitud ni siquiera se pudo publicar (broker caído).</summary>
    ErrorComunicacion,
}

/// <summary>Resultado de la fase 1 para una sede.</summary>
public sealed class RespuestaSedeReserva
{
    private readonly ResultadoLineaCarga[] _lineas;

    internal RespuestaSedeReserva(string codigoSede, EstadoRespuestaSede estado, string? motivo, ResultadoLineaCarga[] lineas)
    {
        CodigoSede = codigoSede;
        Estado = estado;
        Motivo = motivo;
        _lineas = lineas;
    }

    public string CodigoSede { get; }

    public EstadoRespuestaSede Estado { get; }

    public bool Aceptada => Estado == EstadoRespuestaSede.Aceptada;

    public string? Motivo { get; }

    /// <summary>Detalle por producto (solicitado, reservado, disponible); vacío si no hubo respuesta.</summary>
    public ResultadoLineaCarga[] ObtenerLineas()
    {
        var copia = new ResultadoLineaCarga[_lineas.Length];
        for (int i = 0; i < _lineas.Length; i++)
        {
            copia[i] = _lineas[i];
        }
        return copia;
    }

    internal static RespuestaSedeReserva DesdeCarga(string codigoSede, RespuestaReservaCarga carga)
    {
        ResultadoLineaCarga?[] origen = carga.Lineas ?? Array.Empty<ResultadoLineaCarga?>();
        int validas = 0;
        foreach (ResultadoLineaCarga? linea in origen)
        {
            if (linea is not null)
            {
                validas++;
            }
        }

        var lineas = new ResultadoLineaCarga[validas];
        int posicion = 0;
        foreach (ResultadoLineaCarga? linea in origen)
        {
            if (linea is not null)
            {
                lineas[posicion++] = linea;
            }
        }

        return carga.Aceptada
            ? new RespuestaSedeReserva(codigoSede, EstadoRespuestaSede.Aceptada, null, lineas)
            : new RespuestaSedeReserva(codigoSede, EstadoRespuestaSede.Rechazada, carga.Motivo ?? "Rechazada sin motivo.", lineas);
    }

    public override string ToString() => Motivo is null ? $"{CodigoSede}: {Estado}" : $"{CodigoSede}: {Estado} ({Motivo})";
}

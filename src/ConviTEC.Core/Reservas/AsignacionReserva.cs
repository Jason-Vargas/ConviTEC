using System;
using ConviTEC.Domain.Inventarios;

namespace ConviTEC.Core.Reservas;

/// <summary>Qué debe aportar una sede a un pedido: el coordinador le pide reservar estas líneas.</summary>
public sealed class AsignacionReserva
{
    private readonly LineaReserva[] _lineas;

    public AsignacionReserva(string codigoSede, LineaReserva[] lineas)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("La sede de la asignación es obligatoria.", nameof(codigoSede));
        }
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Length == 0)
        {
            throw new ArgumentException($"La asignación a {codigoSede} no tiene líneas.", nameof(lineas));
        }

        _lineas = new LineaReserva[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            _lineas[i] = lineas[i] ?? throw new ArgumentException($"La línea {i} de la asignación es nula.", nameof(lineas));
            for (int j = 0; j < i; j++)
            {
                if (_lineas[j].CodigoProducto == _lineas[i].CodigoProducto)
                {
                    throw new ArgumentException($"El producto {_lineas[i].CodigoProducto} se repite en la asignación a {codigoSede}.", nameof(lineas));
                }
            }
        }
        CodigoSede = codigoSede.Trim().ToUpperInvariant();
    }

    public string CodigoSede { get; }

    public LineaReserva[] ObtenerLineas()
    {
        var copia = new LineaReserva[_lineas.Length];
        for (int i = 0; i < _lineas.Length; i++)
        {
            copia[i] = _lineas[i];
        }
        return copia;
    }
}

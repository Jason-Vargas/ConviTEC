using System;
using System.Globalization;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.DataStructures.Ordenamiento;

namespace ConviTEC.Core.Entregas;

/// <summary>
/// Salidas diarias de los vehículos de reparto de una sede (enunciado: "Cada sede realiza dos salidas diarias, a las
/// 11:00 a.m. y 3:00 p.m. El vehículo parte de la sede donde se registraron los pedidos").
/// <para>
/// Las horas NO están en el código: vienen de la configuración (<c>ConviTEC:SalidasDiarias</c>, p. ej. "11:00" y "15:00")
/// y aquí se validan: formato HH:mm, al menos una hora y sin repetidos. Se guardan ordenadas (con el
/// <see cref="MergeSort"/> propio).
/// </para>
/// </summary>
public sealed class HorarioSalidas
{
    private static readonly string[] FormatosAceptados = { "HH:mm", "H:mm" };

    private readonly TimeOnly[] _horas;

    /// <param name="horas">Horas del día de las salidas (al menos una, sin repetidas).</param>
    public HorarioSalidas(TimeOnly[] horas)
    {
        ArgumentNullException.ThrowIfNull(horas);
        if (horas.Length == 0)
        {
            throw new ArgumentException("Debe configurarse al menos una salida diaria.", nameof(horas));
        }

        var copia = (TimeOnly[])horas.Clone();
        MergeSort.Ordenar(copia, (a, b) => a.CompareTo(b));
        for (int i = 1; i < copia.Length; i++)
        {
            if (copia[i] == copia[i - 1])
            {
                throw new ArgumentException($"La salida {Formatear(copia[i])} está repetida.", nameof(horas));
            }
        }
        _horas = copia;
    }

    /// <summary>
    /// Crea el horario desde textos "HH:mm" (como vienen de la configuración). Lanza <see cref="ArgumentException"/>
    /// con un mensaje claro si falta alguna, el formato es inválido o hay repetidas.
    /// </summary>
    public static HorarioSalidas Desde(string?[]? textos)
    {
        if (textos is null || textos.Length == 0)
        {
            throw new ArgumentException("No hay salidas diarias configuradas (ConviTEC:SalidasDiarias, p. ej. [\"11:00\", \"15:00\"]).", nameof(textos));
        }

        var horas = new TimeOnly[textos.Length];
        for (int i = 0; i < textos.Length; i++)
        {
            string? texto = textos[i]?.Trim();
            if (string.IsNullOrEmpty(texto) ||
                !TimeOnly.TryParseExact(texto, FormatosAceptados, CultureInfo.InvariantCulture, DateTimeStyles.None, out horas[i]))
            {
                throw new ArgumentException($"La salida diaria '{textos[i]}' no es una hora válida; use el formato HH:mm (p. ej. 11:00 o 15:00).",
                    nameof(textos));
            }
        }
        return new HorarioSalidas(horas);
    }

    /// <summary>Cantidad de salidas por día.</summary>
    public int CantidadPorDia => _horas.Length;

    /// <summary>Copia de las horas de salida, de la más temprana a la más tardía.</summary>
    public TimeOnly[] ObtenerHoras() => (TimeOnly[])_horas.Clone();

    /// <summary>Las horas como texto "HH:mm".</summary>
    public string[] ObtenerTextos()
    {
        var textos = new string[_horas.Length];
        for (int i = 0; i < _horas.Length; i++)
        {
            textos[i] = Formatear(_horas[i]);
        }
        return textos;
    }

    /// <summary>
    /// Próxima salida a partir de <paramref name="ahora"/> (incluida si coincide exactamente). Si ya pasaron todas las de
    /// hoy, es la primera de mañana (después de las 15:00 → 11:00 del día siguiente).
    /// </summary>
    public DateTime ProximaSalida(DateTime ahora) => ProximasSalidas(ahora, 1)[0];

    /// <summary>Las próximas <paramref name="cantidad"/> salidas a partir de <paramref name="ahora"/>, en orden cronológico.</summary>
    public DateTime[] ProximasSalidas(DateTime ahora, int cantidad)
    {
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), cantidad, "La cantidad de salidas debe ser mayor que cero.");
        }

        var salidas = new DateTime[cantidad];
        int encontradas = 0;
        for (int dia = 0; encontradas < cantidad; dia++)
        {
            DateTime fecha = ahora.Date.AddDays(dia);
            foreach (TimeOnly hora in _horas)
            {
                DateTime salida = fecha + hora.ToTimeSpan();
                if (salida >= ahora && encontradas < cantidad)
                {
                    salidas[encontradas++] = salida;
                }
            }
        }
        return salidas;
    }

    /// <summary>
    /// ¿<paramref name="salida"/> coincide exactamente con una de las horas configuradas (segundos en cero)?
    /// La fecha puede ser cualquiera; el límite de fechas lo decide quien la usa.
    /// </summary>
    public bool EsSalidaProgramada(DateTime salida)
    {
        if (salida.Second != 0 || salida.Millisecond != 0 || salida.Ticks % TimeSpan.TicksPerMinute != 0)
        {
            return false;
        }

        var hora = TimeOnly.FromDateTime(salida);
        foreach (TimeOnly configurada in _horas)
        {
            if (configurada == hora)
            {
                return true;
            }
        }
        return false;
    }

    private static string Formatear(TimeOnly hora) => hora.ToString("HH:mm", CultureInfo.InvariantCulture);
}

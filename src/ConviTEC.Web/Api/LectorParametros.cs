using System;
using System.Globalization;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Web.Api;

/// <summary>
/// Lectura de parámetros de consulta (?orden=, ?estado=, ?n=...) con mensajes claros en español.
/// Se reciben como texto para validar aquí, en vez de dejar que ASP.NET responda un 400 genérico en inglés.
/// </summary>
public static class LectorParametros
{
    /// <summary>"asc"/"ascendente" o "desc"/"descendente" (sin distinguir mayúsculas). Vacío → <paramref name="porDefecto"/>.</summary>
    public static OrdenFecha Orden(string? valor, OrdenFecha porDefecto = OrdenFecha.Descendente)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return porDefecto;
        }
        string normalizado = valor.Trim().ToLowerInvariant();
        if (normalizado is "asc" or "ascendente")
        {
            return OrdenFecha.Ascendente;
        }
        if (normalizado is "desc" or "descendente")
        {
            return OrdenFecha.Descendente;
        }
        throw new SolicitudInvalidaException($"El parámetro orden='{valor}' no es válido. Use 'asc' o 'desc'.");
    }

    /// <summary>Nombre de un <see cref="EstadoPedido"/> (sin distinguir mayúsculas). Vacío → null (todos los estados).</summary>
    public static EstadoPedido? Estado(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }
        // Se comparan los nombres uno a uno (Enum.TryParse aceptaría números como "7").
        foreach (EstadoPedido estado in Enum.GetValues<EstadoPedido>())
        {
            if (string.Equals(estado.ToString(), valor.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return estado;
            }
        }
        throw new SolicitudInvalidaException(
            $"El parámetro estado='{valor}' no es válido. Valores posibles: {string.Join(", ", Enum.GetNames<EstadoPedido>())}.");
    }

    /// <summary>Entero en [<paramref name="minimo"/>, <paramref name="maximo"/>]. Vacío → <paramref name="porDefecto"/>.</summary>
    public static int Entero(string? valor, string nombre, int porDefecto, int minimo, int maximo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return porDefecto;
        }
        if (!int.TryParse(valor.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int numero))
        {
            throw new SolicitudInvalidaException($"El parámetro {nombre}='{valor}' debe ser un número entero.");
        }
        if (numero < minimo || numero > maximo)
        {
            throw new SolicitudInvalidaException($"El parámetro {nombre} debe estar entre {minimo} y {maximo} (se recibió {numero}).");
        }
        return numero;
    }
}

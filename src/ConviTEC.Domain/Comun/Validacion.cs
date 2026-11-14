using System;

namespace ConviTEC.Domain.Comun;

/// <summary>
/// Validaciones reutilizadas por los constructores y métodos de las entidades.
/// Lanzan ArgumentException / ArgumentOutOfRangeException con mensajes en español.
/// </summary>
internal static class Validacion
{
    /// <summary>Exige un texto no vacío y lo devuelve sin espacios sobrantes.</summary>
    public static string TextoRequerido(string? valor, string nombreParametro, string descripcion)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            throw new ArgumentException($"{descripcion}: es obligatorio y no puede estar vacío.", nombreParametro);
        }
        return valor.Trim();
    }

    /// <summary>
    /// Exige un código no vacío y lo normaliza a MAYÚSCULAS sin espacios sobrantes,
    /// para que "p001" y "P001 " se consideren el mismo código.
    /// </summary>
    public static string Codigo(string? valor, string nombreParametro, string descripcion)
    {
        return TextoRequerido(valor, nombreParametro, descripcion).ToUpperInvariant();
    }

    /// <summary>Texto opcional: null se convierte en cadena vacía.</summary>
    public static string TextoOpcional(string? valor) => valor?.Trim() ?? string.Empty;

    public static int EnteroPositivo(int valor, string nombreParametro, string descripcion)
    {
        if (valor <= 0)
        {
            throw new ArgumentOutOfRangeException(nombreParametro, valor, $"{descripcion}: debe ser mayor que cero.");
        }
        return valor;
    }

    public static int EnteroNoNegativo(int valor, string nombreParametro, string descripcion)
    {
        if (valor < 0)
        {
            throw new ArgumentOutOfRangeException(nombreParametro, valor, $"{descripcion}: no puede ser negativo.");
        }
        return valor;
    }

    public static decimal MontoNoNegativo(decimal valor, string nombreParametro, string descripcion)
    {
        if (valor < 0)
        {
            throw new ArgumentOutOfRangeException(nombreParametro, valor, $"{descripcion}: no puede ser negativo.");
        }
        return valor;
    }

    public static T NoNulo<T>(T? valor, string nombreParametro, string descripcion) where T : class
    {
        return valor ?? throw new ArgumentNullException(nombreParametro, $"{descripcion}: es obligatorio.");
    }
}

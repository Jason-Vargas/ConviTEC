using System;

namespace ConviTEC.Web.Configuracion;

/// <summary>
/// Atajos de línea de comandos para levantar sedes rápido:
/// <code>dotnet run --project src/ConviTEC.Web -- --sede SJO --puerto 5103 --rabbit 192.168.1.50</code>
/// Se traducen a las claves normales de configuración (<c>--ConviTEC:CodigoSede=SJO</c>, ...) antes de crear el host,
/// así que tienen la misma prioridad que cualquier otro argumento. Se aceptan las formas <c>--sede SJO</c> y <c>--sede=SJO</c>.
/// </summary>
public static class ArgumentosSede
{
    /// <summary>Atajo → clave de configuración. Arreglo de pares (sin diccionarios, por las reglas del proyecto).</summary>
    private static readonly string[,] Atajos =
    {
        { "--sede", "ConviTEC:CodigoSede" },
        { "--puerto", "ConviTEC:PuertoHttp" },
        { "--rabbit", "ConviTEC:RabbitMQ:Host" },
        { "--rabbit-puerto", "ConviTEC:RabbitMQ:Puerto" },
        { "--datos", "ConviTEC:DirectorioDatos" },
    };

    /// <summary>Devuelve los argumentos con los atajos reemplazados; el resto se deja igual.</summary>
    public static string[] Traducir(string[] argumentos)
    {
        ArgumentNullException.ThrowIfNull(argumentos);

        var resultado = new string[argumentos.Length];
        int cantidad = 0;
        for (int i = 0; i < argumentos.Length; i++)
        {
            string argumento = argumentos[i];
            string nombre = argumento;
            string? valor = null;
            int igual = argumento.IndexOf('=');
            if (igual > 0)
            {
                nombre = argumento.Substring(0, igual);
                valor = argumento.Substring(igual + 1);
            }

            string? clave = BuscarClave(nombre);
            if (clave is null)
            {
                resultado[cantidad++] = argumento;
                continue;
            }

            if (valor is null)
            {
                if (i + 1 >= argumentos.Length || argumentos[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Falta el valor del argumento {nombre} (ejemplo: {nombre} VALOR).");
                }
                valor = argumentos[++i];
            }
            resultado[cantidad++] = $"--{clave}={valor}";
        }

        var final = new string[cantidad];
        for (int i = 0; i < cantidad; i++)
        {
            final[i] = resultado[i];
        }
        return final;
    }

    private static string? BuscarClave(string nombre)
    {
        for (int i = 0; i < Atajos.GetLength(0); i++)
        {
            if (string.Equals(Atajos[i, 0], nombre, StringComparison.OrdinalIgnoreCase))
            {
                return Atajos[i, 1];
            }
        }
        return null;
    }
}

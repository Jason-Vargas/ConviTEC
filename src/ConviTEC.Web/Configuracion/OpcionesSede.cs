using System;
using System.IO;
using ConviTEC.Core.Entregas;
using ConviTEC.Messaging;
using Microsoft.Extensions.Configuration;

namespace ConviTEC.Web.Configuracion;

/// <summary>
/// Configuración de UNA sede (sección <c>ConviTEC</c>). Cualquier valor se puede sobrescribir:
/// <list type="bullet">
/// <item>Variables de entorno: <c>ConviTEC__CodigoSede=LIB</c>, <c>ConviTEC__RabbitMQ__Host=192.168.1.10</c>.</item>
/// <item>Argumentos: <c>dotnet run -- --ConviTEC:CodigoSede=LIB --ConviTEC:PuertoHttp=5101</c>.</item>
/// </list>
/// </summary>
public sealed class OpcionesSede
{
    /// <summary>Código de la sede que ejecuta esta instancia; debe existir en grafo.json.</summary>
    public string CodigoSede { get; set; } = string.Empty;

    /// <summary>Raíz de datos: la sede usa {DirectorioDatos}/{CODIGO}/. Relativa a la carpeta del proyecto web.</summary>
    public string DirectorioDatos { get; set; } = "data";

    /// <summary>Carpeta de la semilla; por defecto {DirectorioDatos}/seed.</summary>
    public string? DirectorioSemilla { get; set; }

    /// <summary>Archivo de la red; por defecto {DirectorioDatos}/grafo.json.</summary>
    public string? ArchivoRed { get; set; }

    /// <summary>
    /// Puerto HTTP. Si se indica, la sede escucha en http://0.0.0.0:{PuertoHttp} (accesible desde otras computadoras).
    /// Si no, se usa la URL del perfil de lanzamiento o de ASPNETCORE_URLS.
    /// </summary>
    public int? PuertoHttp { get; set; }

    /// <summary>Segundos que el coordinador espera la respuesta de cada sede a una solicitud de reserva.</summary>
    public double PlazoRespuestaSegundos { get; set; } = 5;

    /// <summary>
    /// Horas de las salidas diarias de los vehículos de reparto (formato HH:mm), p. ej. ["11:00", "15:00"].
    /// Para sobrescribirlas con variables de entorno hay que indicar la lista completa por posición:
    /// ConviTEC__SalidasDiarias__0=09:00 y ConviTEC__SalidasDiarias__1=14:00 (si no, se mezclan con las de appsettings.json).
    /// </summary>
    public string[] SalidasDiarias { get; set; } = Array.Empty<string>();

    public OpcionesRabbitMq RabbitMQ { get; set; } = new();

    /// <summary>Horario validado de las salidas diarias (<see cref="SalidasDiarias"/>).</summary>
    public HorarioSalidas CrearHorarioSalidas()
    {
        try
        {
            return HorarioSalidas.Desde(SalidasDiarias);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException($"ConviTEC:SalidasDiarias inválido. {ex.Message}", ex);
        }
    }

    /// <summary>Lee la sección, resuelve rutas relativas contra <paramref name="raizContenido"/> y valida.</summary>
    public static OpcionesSede Cargar(IConfiguration configuracion, string raizContenido)
    {
        OpcionesSede opciones = configuracion.GetSection("ConviTEC").Get<OpcionesSede>() ?? new OpcionesSede();

        if (string.IsNullOrWhiteSpace(opciones.CodigoSede))
        {
            throw new InvalidOperationException(
                "Falta ConviTEC:CodigoSede. Indíquelo en appsettings.json, con la variable ConviTEC__CodigoSede " +
                "o con el argumento --ConviTEC:CodigoSede=XXX.");
        }
        opciones.CodigoSede = opciones.CodigoSede.Trim().ToUpperInvariant();

        if (opciones.PuertoHttp is <= 0 or > 65535)
        {
            throw new InvalidOperationException($"ConviTEC:PuertoHttp = {opciones.PuertoHttp} no es un puerto válido.");
        }
        if (opciones.PlazoRespuestaSegundos <= 0)
        {
            throw new InvalidOperationException("ConviTEC:PlazoRespuestaSegundos debe ser mayor que cero.");
        }

        opciones.DirectorioDatos = Resolver(raizContenido, opciones.DirectorioDatos);
        opciones.DirectorioSemilla = Resolver(raizContenido, opciones.DirectorioSemilla ?? Path.Combine(opciones.DirectorioDatos, "seed"));
        opciones.ArchivoRed = Resolver(raizContenido, opciones.ArchivoRed ?? Path.Combine(opciones.DirectorioDatos, "grafo.json"));

        opciones.CrearHorarioSalidas(); // Falla al arrancar si las salidas están mal escritas o faltan.

        try
        {
            opciones.RabbitMQ.Validar();
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
        return opciones;
    }

    private static string Resolver(string raiz, string ruta) =>
        Path.GetFullPath(Path.IsPathRooted(ruta) ? ruta : Path.Combine(raiz, ruta));
}

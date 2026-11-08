using System;
using System.Text.Json;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Web.Api.Dtos;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Web.Api;

/// <summary>
/// Middleware que convierte las excepciones de las rutas /api en respuestas JSON (<see cref="ErrorDto"/>) con el código
/// HTTP adecuado y un mensaje claro en español. Las demás capas lanzan excepciones de dominio; aquí se traducen:
/// <list type="table">
/// <item><term>400</term><description>Solicitud inválida: JSON mal formado, argumentos inválidos.</description></item>
/// <item><term>404</term><description>Elemento inexistente (producto, pedido, ubicación...).</description></item>
/// <item><term>409</term><description>Conflicto con el estado actual: clave duplicada, stock insuficiente, transición inválida.</description></item>
/// <item><term>503</term><description>Sin comunicación con las demás sedes (RabbitMQ caído).</description></item>
/// <item><term>500</term><description>Error al guardar los datos o error inesperado (se registra en el log).</description></item>
/// </list>
/// </summary>
public sealed class ManejadorErroresApi
{
    private readonly RequestDelegate _siguiente;
    private readonly ILogger<ManejadorErroresApi> _logger;

    public ManejadorErroresApi(RequestDelegate siguiente, ILogger<ManejadorErroresApi> logger)
    {
        _siguiente = siguiente;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext contexto)
    {
        try
        {
            await _siguiente(contexto);
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            // El cliente cerró la conexión: no hay a quién responder.
        }
        catch (Exception ex) when (contexto.Request.Path.StartsWithSegments("/api") && !contexto.Response.HasStarted)
        {
            ErrorDto error = Traducir(ex);
            if (error.Estado >= 500)
            {
                _logger.LogError(ex, "Error {Estado} en {Metodo} {Ruta}.", error.Estado, contexto.Request.Method, contexto.Request.Path);
            }
            else
            {
                _logger.LogInformation("Solicitud rechazada ({Estado}) en {Metodo} {Ruta}: {Mensaje}",
                    error.Estado, contexto.Request.Method, contexto.Request.Path, error.Error);
            }

            contexto.Response.Clear();
            contexto.Response.StatusCode = error.Estado;
            await contexto.Response.WriteAsJsonAsync(error);
        }
    }

    /// <summary>Excepción → código HTTP + mensaje. Público para poder probarlo sin servidor.</summary>
    public static ErrorDto Traducir(Exception ex)
    {
        switch (ex)
        {
            case SolicitudInvalidaException invalida:
                return new ErrorDto(StatusCodes.Status400BadRequest, invalida.Message, invalida.Detalles);

            case BadHttpRequestException malformada:
                // Lo lanza ASP.NET al leer el cuerpo (JSON inválido, tipo incorrecto, cuerpo vacío...).
                string detalle = malformada.InnerException is JsonException interna ? interna.Message : malformada.Message;
                return new ErrorDto(StatusCodes.Status400BadRequest,
                    "El cuerpo de la solicitud no es JSON válido o no tiene el formato esperado.", new[] { detalle });

            case JsonException json:
                return new ErrorDto(StatusCodes.Status400BadRequest,
                    "El cuerpo de la solicitud no es JSON válido o no tiene el formato esperado.", new[] { json.Message });

            case ElementoNoEncontradoException noEncontrado:
                return Simple(StatusCodes.Status404NotFound, noEncontrado.Message);

            case ClaveDuplicadaException duplicada:
                return Simple(StatusCodes.Status409Conflict, duplicada.Message);

            case StockInsuficienteException stock:
                return Simple(StatusCodes.Status409Conflict, stock.Message);

            case TransicionEstadoInvalidaException transicion:
                return Simple(StatusCodes.Status409Conflict, transicion.Message);

            case ArgumentException argumento:
                // Incluye ArgumentNullException y ArgumentOutOfRangeException (validaciones de servicios y dominio).
                return Simple(StatusCodes.Status400BadRequest, QuitarNombreParametro(argumento));

            case ComunicacionNoDisponibleException comunicacion:
                return new ErrorDto(StatusCodes.Status503ServiceUnavailable,
                    "No hay comunicación con las demás sedes (RabbitMQ no disponible). Intente de nuevo en unos segundos.",
                    new[] { comunicacion.Message });

            case ErrorPersistenciaException persistencia:
                return new ErrorDto(StatusCodes.Status500InternalServerError,
                    "No se pudieron guardar los datos de la sede; el cambio no se aplicó.", new[] { persistencia.Message });

            default:
                return Simple(StatusCodes.Status500InternalServerError,
                    "Ocurrió un error inesperado en la sede. Revise el log del servidor.");
        }
    }

    private static ErrorDto Simple(int estado, string mensaje) => new(estado, mensaje, Array.Empty<string>());

    /// <summary>ArgumentException agrega " (Parameter 'x')" al mensaje; para el usuario final sobra.</summary>
    private static string QuitarNombreParametro(ArgumentException ex)
    {
        string mensaje = ex.Message;
        if (ex.ParamName is not null)
        {
            int indice = mensaje.LastIndexOf(" (Parameter '", StringComparison.Ordinal);
            if (indice < 0)
            {
                indice = mensaje.LastIndexOf(" (Parámetro '", StringComparison.Ordinal);
            }
            if (indice > 0)
            {
                mensaje = mensaje.Substring(0, indice);
            }
        }
        // ArgumentOutOfRangeException agrega una línea con el valor ("Actual value was ..."): se quita también.
        int salto = mensaje.IndexOf('\n');
        return (salto > 0 ? mensaje.Substring(0, salto) : mensaje).Trim();
    }
}

using System;
using ConviTEC.Web.Api.Dtos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Web.Api.Endpoints;

/// <summary>Registra todas las rutas de la API de la sede.</summary>
public static class RutasApi
{
    public static void MapearApiConviTEC(this IEndpointRouteBuilder rutas)
    {
        EndpointsSede.Mapear(rutas);
        EndpointsInventario.Mapear(rutas);
        EndpointsPedidos.Mapear(rutas);
        EndpointsEntregas.Mapear(rutas);
        EndpointsEstadisticas.Mapear(rutas);
        EndpointsEstadisticasGlobales.Mapear(rutas);

        // Cualquier otra petición /api/... llega aquí: se responde en JSON con el motivo real.
        rutas.Map("/api/{**resto}", (HttpContext contexto, EndpointDataSource fuente) => ResponderNoAtendida(contexto, fuente));
    }

    /// <summary>
    /// Distingue por qué ninguna ruta atendió la petición:
    /// 405 si la ruta existe con otro método, 415 si existe con ese método pero el cuerpo no es JSON
    /// (ASP.NET descarta la ruta por el Content-Type) y 404 si la ruta no existe.
    /// </summary>
    private static IResult ResponderNoAtendida(HttpContext contexto, EndpointDataSource fuente)
    {
        string ruta = contexto.Request.Path.Value ?? string.Empty;
        string metodo = contexto.Request.Method;
        string metodosRuta = string.Empty;
        bool mismoMetodo = false;

        foreach (Endpoint endpoint in fuente.Endpoints)
        {
            if (endpoint is not RouteEndpoint rutaEndpoint
                || !string.Equals(rutaEndpoint.RoutePattern.RawText, ruta, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            HttpMethodMetadata? metodos = endpoint.Metadata.GetMetadata<HttpMethodMetadata>();
            if (metodos is null)
            {
                continue;
            }
            foreach (string permitido in metodos.HttpMethods)
            {
                mismoMetodo |= string.Equals(permitido, metodo, StringComparison.OrdinalIgnoreCase);
                metodosRuta = metodosRuta.Length == 0 ? permitido : $"{metodosRuta}, {permitido}";
            }
        }

        if (mismoMetodo)
        {
            return Error(StatusCodes.Status415UnsupportedMediaType,
                $"El cuerpo de {metodo} {ruta} debe enviarse como JSON (Content-Type: application/json).");
        }
        if (metodosRuta.Length > 0)
        {
            contexto.Response.Headers.Allow = metodosRuta;
            return Error(StatusCodes.Status405MethodNotAllowed, $"La ruta {ruta} no admite {metodo}; use {metodosRuta}.");
        }
        return Error(StatusCodes.Status404NotFound, $"La ruta {metodo} {ruta} no existe en la API.");
    }

    private static IResult Error(int estado, string mensaje) =>
        Results.Json(new ErrorDto(estado, mensaje, Array.Empty<string>()), statusCode: estado);
}

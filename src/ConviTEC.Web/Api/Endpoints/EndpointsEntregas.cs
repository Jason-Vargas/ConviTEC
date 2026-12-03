using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Web.Api.Dtos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Web.Api.Endpoints;

/// <summary>
/// Entregas con el planificador voraz:
/// <list type="bullet">
/// <item>GET /api/entregas/siguiente?desde=&amp;acumulado= y GET /api/entregas/plan: consultas sin efectos.</item>
/// <item>POST /api/entregas/entregar-siguiente (paso a paso) y POST /api/entregas/recorrido-completo.</item>
/// </list>
/// El servidor no guarda en qué punto va el recorrido: el cliente envía la ubicación y los minutos acumulados que le
/// devolvió el paso anterior (<see cref="ResultadoEntregasDto.UbicacionFinal"/> y <see cref="ResultadoEntregasDto.TiempoTotalMinutos"/>).
/// <para>
/// Fechas de entrega: la salida se toma como "ahora − minutos acumulados", así la llegada a cada parada es
/// ahora + tramo. Nunca queda antes de la creación del pedido aunque entre un paso y otro pase mucho tiempo real.
/// </para>
/// </summary>
public static class EndpointsEntregas
{
    /// <summary>Tope de minutos acumulados que se acepta (una semana); evita desbordes con valores absurdos.</summary>
    private const int MaximoAcumulado = 7 * 24 * 60;

    public static void Mapear(IEndpointRouteBuilder rutas)
    {
        rutas.MapGet("/api/entregas/siguiente", (string? desde, string? acumulado, ServicioEntregas entregas,
            GrafoDistribucion red, ServicioInventario inventario) =>
        {
            string origen = ValidarUbicacion(desde, red, entregas.UbicacionSede);
            int previo = LectorParametros.Entero(acumulado, "acumulado", 0, 0, MaximoAcumulado);
            SiguienteEntrega siguiente = entregas.CalcularSiguienteEntrega(origen, previo);
            ParadaDto? parada = siguiente.Parada is null ? null : MapeadorDtos.Parada(siguiente.Parada, Nombres(inventario));
            return Results.Ok(new SiguienteEntregaDto(siguiente.Estado.ToString(), origen, previo, parada,
                MapeadorDtos.NoEntregables(siguiente.ObtenerNoEntregables()), MensajeSiguiente(siguiente, origen)));
        });

        rutas.MapGet("/api/entregas/plan", (ServicioEntregas entregas, ServicioInventario inventario) =>
        {
            RecorridoEntregas plan = entregas.PlanificarRecorrido();
            return Results.Ok(new PlanRecorridoDto(plan.UbicacionInicial, plan.UbicacionFinal, plan.TiempoTotalMinutos,
                MapeadorDtos.Paradas(plan.ObtenerParadas(), Nombres(inventario)), MapeadorDtos.NoEntregables(plan.ObtenerNoEntregables())));
        });

        rutas.MapPost("/api/entregas/entregar-siguiente", async (HttpRequest peticion, ServicioEntregas entregas,
            GrafoDistribucion red, ServicioInventario inventario, SincronizadorEstadisticas estadisticas,
            CancellationToken cancelacion) =>
        {
            SolicitudEntregaDto? solicitud = await LeerCuerpoOpcionalAsync(peticion, cancelacion);
            string origen = ValidarUbicacion(solicitud?.Desde, red, entregas.UbicacionSede);
            int previo = solicitud?.TiempoAcumulado ?? 0;
            if (previo < 0 || previo > MaximoAcumulado)
            {
                throw new SolicitudInvalidaException($"tiempoAcumulado debe estar entre 0 y {MaximoAcumulado} minutos (se recibió {previo}).");
            }

            ResultadoEntregas resultado = entregas.EjecutarSiguienteEntrega(DateTime.Now.AddMinutes(-previo), origen, previo);
            await PublicarEstadisticasSiHuboVentasAsync(resultado, estadisticas);
            return Results.Ok(Resultado(resultado, inventario, recorridoCompleto: false));
        });

        rutas.MapPost("/api/entregas/recorrido-completo", async (ServicioEntregas entregas, ServicioInventario inventario,
            SincronizadorEstadisticas estadisticas) =>
        {
            ResultadoEntregas resultado = entregas.EjecutarRecorridoCompleto(DateTime.Now);
            await PublicarEstadisticasSiHuboVentasAsync(resultado, estadisticas);
            return Results.Ok(Resultado(resultado, inventario, recorridoCompleto: true));
        });
    }

    /// <summary>
    /// Tras entregar pedidos (que generan ventas) difunde las estadísticas actualizadas a las demás sedes. Mejor esfuerzo:
    /// si no hay broker la entrega ya quedó guardada y la siguiente publicación (o la sincronización) lo corrige. No se
    /// enlaza al cierre de la petición: la entrega ya ocurrió y la difusión debe completarse.
    /// </summary>
    private static Task PublicarEstadisticasSiHuboVentasAsync(ResultadoEntregas resultado, SincronizadorEstadisticas estadisticas) =>
        resultado.ObtenerVentas().Length > 0 ? estadisticas.PublicarAsync(null, CancellationToken.None) : Task.CompletedTask;

    /// <summary>
    /// El cuerpo es opcional (sin cuerpo = parte de la sede). Se lee a mano porque, con un parámetro de cuerpo, ASP.NET
    /// descarta la ruta cuando la petición no trae Content-Type, aunque no tenga cuerpo.
    /// </summary>
    private static async Task<SolicitudEntregaDto?> LeerCuerpoOpcionalAsync(HttpRequest peticion, CancellationToken cancelacion)
    {
        bool hayCuerpo = peticion.ContentLength > 0 || (peticion.ContentLength is null && peticion.HasJsonContentType());
        if (!hayCuerpo)
        {
            return null;
        }
        if (!peticion.HasJsonContentType())
        {
            throw new SolicitudInvalidaException("El cuerpo debe enviarse como JSON (Content-Type: application/json).");
        }
        return await peticion.ReadFromJsonAsync<SolicitudEntregaDto>(cancelacion);
    }

    /// <summary>Ubicación vacía → la de la sede. Inexistente → 400 con mensaje claro. Devuelve el nombre canónico.</summary>
    private static string ValidarUbicacion(string? desde, GrafoDistribucion red, string porDefecto)
    {
        if (string.IsNullOrWhiteSpace(desde))
        {
            return porDefecto;
        }
        if (!red.ContieneVertice(desde))
        {
            throw new SolicitudInvalidaException($"La ubicación '{desde.Trim()}' no existe en la red de distribución.");
        }
        return red.ObtenerNombreCanonico(desde);
    }

    private static ResultadoEntregasDto Resultado(ResultadoEntregas resultado, ServicioInventario inventario, bool recorridoCompleto)
    {
        ParadaEntrega[] paradas = resultado.ObtenerParadas();
        int pedidos = 0;
        foreach (ParadaEntrega parada in paradas)
        {
            pedidos += parada.CantidadPedidos;
        }

        string mensaje;
        if (!resultado.HuboEntregas)
        {
            mensaje = resultado.ObtenerNoEntregables().Length > 0
                ? $"Hay pedidos pendientes, pero ninguno es alcanzable desde {resultado.UbicacionInicial}."
                : "No hay pedidos pendientes de entrega.";
        }
        else if (!recorridoCompleto)
        {
            mensaje = $"Entregado en {paradas[0].Destino}: {pedidos} pedido(s), tramo de {paradas[0].TiempoTramoMinutos} min " +
                      $"(acumulado {resultado.TiempoTotalMinutos} min).";
        }
        else
        {
            mensaje = $"Recorrido completo: {paradas.Length} parada(s), {pedidos} pedido(s) entregado(s) en {resultado.TiempoTotalMinutos} min.";
        }

        return new ResultadoEntregasDto(resultado.HuboEntregas, mensaje, resultado.UbicacionInicial, resultado.UbicacionFinal,
            resultado.TiempoTotalMinutos, MapeadorDtos.Paradas(paradas, Nombres(inventario)),
            MapeadorDtos.Ventas(resultado.ObtenerVentas()), MapeadorDtos.NoEntregables(resultado.ObtenerNoEntregables()));
    }

    private static string MensajeSiguiente(SiguienteEntrega siguiente, string origen) => siguiente.Estado switch
    {
        EstadoSiguienteEntrega.HayEntrega =>
            $"Siguiente parada: {siguiente.Parada!.Destino} ({siguiente.Parada.TiempoTramoMinutos} min desde {origen}), " +
            $"{siguiente.Parada.CantidadPedidos} pedido(s).",
        EstadoSiguienteEntrega.SinPendientes => "No hay pedidos pendientes de entrega.",
        _ => $"Hay pedidos pendientes, pero ninguno es alcanzable desde {origen}.",
    };

    private static ArbolAVL<string, string> Nombres(ServicioInventario inventario) =>
        MapeadorDtos.IndiceNombres(inventario.ObtenerCatalogoGlobal());
}

using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Red;
using ConviTEC.Domain.Sedes;
using ConviTEC.Web.Api.Dtos;
using ConviTEC.Web.Configuracion;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Web.Api.Endpoints;

/// <summary>Información de la instancia y de la red: GET /api/sede, /api/salud y /api/grafo.</summary>
public static class EndpointsSede
{
    public static void Mapear(IEndpointRouteBuilder rutas)
    {
        rutas.MapGet("/api/sede", ObtenerInfoSede);
        rutas.MapGet("/api/salud", ObtenerInfoSede); // Alias histórico (scripts y verificaciones rápidas).
        rutas.MapGet("/api/grafo", ObtenerGrafo);
    }

    /// <summary>Sede actual, estado de RabbitMQ y, por cada sede de la red, si ya se recibió su inventario.</summary>
    private static IResult ObtenerInfoSede(OpcionesSede opciones, GrafoDistribucion red, IRepositorioSede repositorio, IBusMensajes bus,
        ConviTEC.Messaging.BusRabbitMq busRabbit)
    {
        Sede local = red.ObtenerSede(opciones.CodigoSede);
        ArbolAVL<string, bool> alcanzables = IndiceAlcanzables(red, local.UbicacionNodo);

        Sede[] sedes = red.ObtenerSedes();
        var estados = new EstadoSedeDto[sedes.Length];
        for (int i = 0; i < sedes.Length; i++)
        {
            Sede sede = sedes[i];
            bool esLocal = sede.Codigo == local.Codigo;
            int productos = 0;
            bool tieneDatos = esLocal;
            System.DateTime? actualizado = null;
            if (esLocal)
            {
                productos = repositorio.ObtenerInventario().Length;
            }
            else if (repositorio.IntentarObtenerInventarioRemoto(sede.Codigo, out InventarioRemoto? remoto))
            {
                tieneDatos = true;
                productos = remoto.CantidadProductos;
                actualizado = remoto.FechaActualizacion;
            }
            estados[i] = new EstadoSedeDto(sede.Codigo, sede.Nombre, sede.UbicacionNodo, esLocal,
                alcanzables.ContieneClave(sede.UbicacionNodo), tieneDatos, productos, actualizado,
                sede.Ubicacion, sede.Latitud, sede.Longitud);
        }

        return Results.Ok(new InfoSedeDto(local.Codigo, local.Nombre, local.UbicacionNodo, bus.EstaConectado,
            $"{opciones.RabbitMQ.Host}:{opciones.RabbitMQ.Puerto}", estados, repositorio.ObtenerAdvertenciasCarga(),
            local.Ubicacion, local.Latitud, local.Longitud, busRabbit.HayOtraInstanciaConectada));
    }

    /// <summary>Vértices (marcando sedes y si son alcanzables desde la sede local) y aristas, para dibujar el grafo.</summary>
    private static IResult ObtenerGrafo(OpcionesSede opciones, GrafoDistribucion red)
    {
        Sede local = red.ObtenerSede(opciones.CodigoSede);
        ArbolAVL<string, bool> alcanzables = IndiceAlcanzables(red, local.UbicacionNodo);

        string[] vertices = red.ObtenerVertices();
        var nodos = new NodoDto[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            bool esSede = red.IntentarObtenerSedeEnVertice(vertices[i], out Sede? sede);
            nodos[i] = new NodoDto(vertices[i], esSede, sede?.Codigo, sede?.Nombre, esSede && sede!.Codigo == local.Codigo,
                alcanzables.ContieneClave(vertices[i]));
        }

        AristaDto[] aristas = MapeadorDtos.Convertir(red.ObtenerRutas(),
            (Ruta r) => new AristaDto(r.Id, red.ObtenerNombreCanonico(r.Origen), red.ObtenerNombreCanonico(r.Destino), r.TiempoMinutos));
        return Results.Ok(new GrafoDto(local.Codigo, local.UbicacionNodo, nodos, aristas));
    }

    private static ArbolAVL<string, bool> IndiceAlcanzables(GrafoDistribucion red, string origen)
    {
        var indice = new ArbolAVL<string, bool>();
        foreach (string vertice in red.ObtenerAlcanzables(origen))
        {
            indice.InsertarOActualizar(vertice, true);
        }
        return indice;
    }
}

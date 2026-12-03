using System;
using System.Text.Json.Serialization;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Pedidos;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Red;
using ConviTEC.Core.Reservas;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Sedes;
using ConviTEC.Messaging;
using ConviTEC.Persistence;
using ConviTEC.Persistence.Red;
using ConviTEC.Web.Api;
using ConviTEC.Web.Api.Endpoints;
using ConviTEC.Web.Configuracion;
using ConviTEC.Web.Infraestructura;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// =============================================================================
// ConviTEC.Web - Punto de entrada de UNA sede.
// Cada sede (Liberia, Alajuela, San José, Limón, ...) ejecuta esta misma aplicación con su propia
// configuración (sección "ConviTEC": appsettings.json, variables ConviTEC__* o argumentos --ConviTEC:*,
// con atajos: --sede SJO --puerto 5103 --rabbit 192.168.1.50).
// Aquí solo se COMPONEN las capas; la lógica vive en Core, Persistence y Messaging.
// =============================================================================

WebApplicationBuilder builder = WebApplication.CreateBuilder(ArgumentosSede.Traducir(args));
OpcionesSede opciones = OpcionesSede.Cargar(builder.Configuration, builder.Environment.ContentRootPath);

if (opciones.PuertoHttp is int puerto)
{
    // 0.0.0.0: accesible desde otras computadoras de la red (no solo localhost).
    builder.WebHost.UseUrls($"http://0.0.0.0:{puerto}");
}

builder.Services.AddSingleton(opciones);

// API: enums como texto ("PendienteEntrega") y errores de lectura del cuerpo como excepción, para que
// ManejadorErroresApi responda en JSON y en español (por defecto solo se lanzan en Development).
builder.Services.ConfigureHttpJsonOptions(json => json.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<RouteHandlerOptions>(rutas => rutas.ThrowOnBadRequest = true);
builder.Services.AddSingleton(opciones.RabbitMQ);
builder.Services.AddSingleton(opciones.CrearHorarioSalidas());   // Salidas diarias (11:00 y 15:00 por defecto).

// Red de distribución (data/grafo.json). Sin red válida la sede no puede operar: falla al arrancar.
builder.Services.AddSingleton(proveedor =>
{
    ILogger logger = proveedor.GetRequiredService<ILoggerFactory>().CreateLogger("ConviTEC.Red");
    ResultadoCargaRed carga = CargadorRedJson.Cargar(opciones.ArchivoRed!);
    foreach (string advertencia in carga.ObtenerAdvertencias())
    {
        logger.LogWarning("grafo.json: {Advertencia}", advertencia);
    }
    if (!carga.Grafo.IntentarObtenerSede(opciones.CodigoSede, out Sede? sede))
    {
        Sede[] declaradas = carga.Grafo.ObtenerSedes();
        string[] codigos = new string[declaradas.Length];
        for (int i = 0; i < declaradas.Length; i++)
        {
            codigos[i] = $"{declaradas[i].Codigo} ({declaradas[i].Nombre})";
        }
        throw new InvalidOperationException(
            $"La sede '{opciones.CodigoSede}' no está declarada en {opciones.ArchivoRed}. " +
            $"Sedes disponibles: {string.Join(", ", codigos)}. Revise --sede o ConviTEC:CodigoSede.");
    }
    logger.LogInformation("Red cargada: {Vertices} vértices, {Rutas} rutas. Esta instancia es la sede {Sede} ({Nodo}).",
        carga.Grafo.CantidadVertices, carga.Grafo.CantidadRutas, sede.Codigo, sede.UbicacionNodo);
    return carga.Grafo;
});

// Almacenamiento local de la sede (data/{CODIGO}/*.json).
builder.Services.AddSingleton<IRepositorioSede>(proveedor =>
{
    ILogger logger = proveedor.GetRequiredService<ILoggerFactory>().CreateLogger("ConviTEC.Persistencia");
    var repositorio = new RepositorioSedeJson(opciones.CodigoSede, opciones.DirectorioDatos, opciones.DirectorioSemilla);
    foreach (string advertencia in repositorio.ObtenerAdvertenciasCarga())
    {
        logger.LogWarning("Carga de datos: {Advertencia}", advertencia);
    }
    logger.LogInformation("Datos de la sede en {Directorio}.", repositorio.DirectorioSede);
    return repositorio;
});

// Copias de las estadísticas de las demás sedes (data/{CODIGO}/estadisticas_global.json); llegan SOLO por mensajes.
builder.Services.AddSingleton<IRepositorioEstadisticasGlobales>(proveedor =>
{
    ILogger logger = proveedor.GetRequiredService<ILoggerFactory>().CreateLogger("ConviTEC.Persistencia");
    var repositorio = new RepositorioEstadisticasGlobalesJson(opciones.CodigoSede, opciones.DirectorioDatos);
    foreach (string advertencia in repositorio.ObtenerAdvertenciasCarga())
    {
        logger.LogWarning("Carga de estadísticas globales: {Advertencia}", advertencia);
    }
    return repositorio;
});

// Mensajería entre sedes (RabbitMQ) y protocolo de reservas en dos fases.
builder.Services.AddSingleton(proveedor => new BusRabbitMq(opciones.CodigoSede, opciones.RabbitMQ,
    proveedor.GetRequiredService<ILogger<BusRabbitMq>>()));
builder.Services.AddSingleton<IBusMensajes>(proveedor => proveedor.GetRequiredService<BusRabbitMq>());
builder.Services.AddSingleton<GestorRespuestasPendientes>();
builder.Services.AddSingleton<ParticipanteReservas>();
builder.Services.AddSingleton(proveedor => new CoordinadorReservas(
    proveedor.GetRequiredService<IBusMensajes>(),
    proveedor.GetRequiredService<ParticipanteReservas>(),
    proveedor.GetRequiredService<GestorRespuestasPendientes>(),
    TimeSpan.FromSeconds(opciones.PlazoRespuestaSegundos),
    proveedor.GetRequiredService<ILogger<CoordinadorReservas>>()));
builder.Services.AddSingleton<SincronizadorEstadisticas>();
builder.Services.AddSingleton<ProcesadorMensajesSede>();
builder.Services.AddSingleton<PlanificadorEntregas>();

// Servicios de negocio que orquestan todo (inventario, pedidos, entregas, estadísticas).
builder.Services.AddSingleton<ServicioInventario>();
builder.Services.AddSingleton(proveedor => new ServicioPedidos(
    proveedor.GetRequiredService<IRepositorioSede>(),
    proveedor.GetRequiredService<GrafoDistribucion>(),
    proveedor.GetRequiredService<ServicioInventario>(),
    proveedor.GetRequiredService<CoordinadorReservas>(),
    proveedor.GetRequiredService<ILogger<ServicioPedidos>>()));
builder.Services.AddSingleton<ServicioEntregas>();
builder.Services.AddSingleton<ServicioEstadisticas>();
builder.Services.AddSingleton<ServicioEstadisticasGlobales>();

builder.Services.AddHostedService<ServicioMensajeriaSede>();

WebApplication app = builder.Build();

// Se construyen ya la red y el repositorio: un error de configuración detiene el arranque con un mensaje claro.
app.Services.GetRequiredService<GrafoDistribucion>();
app.Services.GetRequiredService<IRepositorioSede>();
app.Services.GetRequiredService<IRepositorioEstadisticasGlobales>();

// Errores de la API → JSON con código HTTP y mensaje claro.
app.UseMiddleware<ManejadorErroresApi>();

// Frontend estático (wwwroot/index.html).
app.UseDefaultFiles();
app.UseStaticFiles();

// API REST de la sede (ver ConviTEC.Web/Api/Endpoints).
app.MapearApiConviTEC();

app.Run();

/// <summary>Punto de entrada; parcial y público para las pruebas de la API (WebApplicationFactory).</summary>
public partial class Program
{
}

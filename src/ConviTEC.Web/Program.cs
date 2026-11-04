using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

// =============================================================================
// ConviTEC.Web - Punto de entrada de UNA sede.
// Cada sede (Liberia, Alajuela, San José, Limón, ...) ejecuta esta misma
// aplicación con su propia configuración (sección "ConviTEC" de appsettings,
// variables de entorno ConviTEC__* o argumentos de línea de comandos).
//
// Por ahora solo se sirve el frontend estático y un endpoint de salud.
// La lógica (servicios, persistencia, mensajería) se conectará más adelante.
// =============================================================================

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

WebApplication app = builder.Build();

// Frontend estático (wwwroot/index.html).
app.UseDefaultFiles();
app.UseStaticFiles();

// Endpoint mínimo para verificar que la instancia de la sede está viva.
app.MapGet("/api/salud", (IConfiguration configuracion) =>
{
    string codigoSede = configuracion["ConviTEC:SedeLocal"] ?? "SIN-CONFIGURAR";
    return Results.Ok(new { sede = codigoSede, estado = "activo" });
});

app.Run();

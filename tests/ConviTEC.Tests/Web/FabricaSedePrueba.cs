using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Tests.Mensajeria;
using ConviTEC.Web.Infraestructura;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ConviTEC.Tests.Web;

/// <summary>
/// Levanta la aplicación web REAL de una sede en memoria (TestServer), con la red y la semilla del repositorio
/// copiadas a una carpeta temporal. RabbitMQ se reemplaza por el bus en memoria (<see cref="RedEnMemoria"/>) y se quita
/// el servicio en segundo plano que se conecta al broker. Varias fábricas pueden compartir la misma red y raíz de datos
/// para simular varias sedes.
/// </summary>
internal sealed class FabricaSedePrueba : WebApplicationFactory<Program>
{
    /// <summary>Opciones JSON iguales a las de la API (camelCase + enums como texto).</summary>
    public static readonly JsonSerializerOptions Json = CrearOpcionesJson();

    private readonly string _codigoSede;
    private readonly string _raizDatos;
    private readonly RedEnMemoria _red;

    public FabricaSedePrueba(string codigoSede, string raizDatos, RedEnMemoria red)
    {
        _codigoSede = codigoSede;
        _raizDatos = raizDatos;
        _red = red;
    }

    /// <summary>Crea una carpeta temporal con data/grafo.json y data/seed/ del repositorio.</summary>
    public static string CrearRaizDatos()
    {
        string raiz = Path.Combine(Path.GetTempPath(), "convitec-pruebas-web", Guid.NewGuid().ToString("N"));
        string datosRepositorio = Path.Combine(BuscarRaizRepositorio(), "data");
        Directory.CreateDirectory(Path.Combine(raiz, "seed", "inventarios"));
        File.Copy(Path.Combine(datosRepositorio, "grafo.json"), Path.Combine(raiz, "grafo.json"));
        File.Copy(Path.Combine(datosRepositorio, "seed", "catalogo.json"), Path.Combine(raiz, "seed", "catalogo.json"));
        foreach (string archivo in Directory.GetFiles(Path.Combine(datosRepositorio, "seed", "inventarios")))
        {
            File.Copy(archivo, Path.Combine(raiz, "seed", "inventarios", Path.GetFileName(archivo)));
        }
        return raiz;
    }

    public static void BorrarRaizDatos(string raiz)
    {
        try
        {
            Directory.Delete(raiz, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    /// <summary>Conecta el procesador de mensajes y sincroniza inventarios (lo que hace la sede al conectar con el broker).</summary>
    public async Task ConectarMensajeriaAsync()
    {
        var procesador = Services.GetRequiredService<ProcesadorMensajesSede>();
        procesador.Conectar();
        await procesador.SincronizarAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConviTEC:CodigoSede", _codigoSede);
        builder.UseSetting("ConviTEC:DirectorioDatos", _raizDatos);
        builder.UseSetting("ConviTEC:PlazoRespuestaSegundos", "5");
        builder.ConfigureTestServices(servicios =>
        {
            for (int i = servicios.Count - 1; i >= 0; i--)
            {
                if (servicios[i].ImplementationType == typeof(ServicioMensajeriaSede))
                {
                    servicios.RemoveAt(i);
                }
            }
            servicios.AddSingleton<IBusMensajes>(_red.CrearBus(_codigoSede));
        });
    }

    private static string BuscarRaizRepositorio()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "ConviTEC.sln")))
        {
            directorio = directorio.Parent;
        }
        return directorio?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio (ConviTEC.sln).");
    }

    private static JsonSerializerOptions CrearOpcionesJson()
    {
        var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opciones.Converters.Add(new JsonStringEnumConverter());
        return opciones;
    }
}

/// <summary>Atajos para leer y enviar JSON con las opciones de la API.</summary>
internal static class ClienteApi
{
    public static async Task<T> LeerAsync<T>(this HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<T>(FabricaSedePrueba.Json))!;

    public static Task<HttpResponseMessage> EnviarAsync(this HttpClient cliente, string ruta, object cuerpo) =>
        cliente.PostAsJsonAsync(ruta, cuerpo, FabricaSedePrueba.Json);

    public static Task<HttpResponseMessage> EnviarTextoAsync(this HttpClient cliente, string ruta, string cuerpo) =>
        cliente.PostAsync(ruta, new StringContent(cuerpo, System.Text.Encoding.UTF8, "application/json"));

    /// <summary>Búsqueda lineal propia (Array.Find está prohibido). Falla la prueba si no hay coincidencia.</summary>
    public static T Buscar<T>(T[] elementos, Func<T, bool> condicion)
    {
        foreach (T elemento in elementos)
        {
            if (condicion(elemento))
            {
                return elemento;
            }
        }
        throw new Xunit.Sdk.XunitException("No se encontró el elemento buscado.");
    }

    public static bool Existe<T>(T[] elementos, Func<T, bool> condicion)
    {
        foreach (T elemento in elementos)
        {
            if (condicion(elemento))
            {
                return true;
            }
        }
        return false;
    }

    public static TDestino[] Mapear<TOrigen, TDestino>(TOrigen[] elementos, Func<TOrigen, TDestino> convertir)
    {
        var resultado = new TDestino[elementos.Length];
        for (int i = 0; i < elementos.Length; i++)
        {
            resultado[i] = convertir(elementos[i]);
        }
        return resultado;
    }
}

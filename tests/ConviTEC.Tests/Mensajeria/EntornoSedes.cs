using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using ConviTEC.Core.Entregas;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Pedidos;
using ConviTEC.Core.Red;
using ConviTEC.Core.Reservas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Persistence;
using ConviTEC.Tests.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConviTEC.Tests.Mensajeria;

/// <summary>
/// Una sede completa de prueba: repositorio JSON real (carpeta temporal) + bus simulado + todos los servicios,
/// sobre la red oficial del enunciado.
/// </summary>
internal sealed class SedePrueba
{
    public SedePrueba(string codigo, RepositorioSedeJson repositorio, BusEnMemoria bus, TimeSpan plazo, GrafoDistribucion grafo)
    {
        Codigo = codigo;
        Repositorio = repositorio;
        Bus = bus;
        Grafo = grafo;
        Gestor = new GestorRespuestasPendientes();
        Participante = new ParticipanteReservas(repositorio, bus, NullLogger<ParticipanteReservas>.Instance);
        Coordinador = new CoordinadorReservas(bus, Participante, Gestor, plazo, NullLogger<CoordinadorReservas>.Instance);
        Estadisticas = new ServicioEstadisticas(repositorio);
        RepositorioEstadisticas = new RepositorioEstadisticasGlobalesJson(codigo, Path.GetDirectoryName(repositorio.DirectorioSede)!);
        Globales = new ServicioEstadisticasGlobales(Estadisticas, RepositorioEstadisticas, grafo);
        Sincronizador = new SincronizadorEstadisticas(Globales, RepositorioEstadisticas, bus, NullLogger<SincronizadorEstadisticas>.Instance);
        Procesador = new ProcesadorMensajesSede(repositorio, Participante, Gestor, bus, NullLogger<ProcesadorMensajesSede>.Instance, Sincronizador);
        Procesador.Conectar();

        Inventario = new ServicioInventario(repositorio, Participante, grafo);
        Pedidos = CrearServicioPedidos(Coordinador);
        Entregas = new ServicioEntregas(repositorio, grafo, new PlanificadorEntregas(grafo), Inventario,
            NullLogger<ServicioEntregas>.Instance);
    }

    public string Codigo { get; }
    public RepositorioSedeJson Repositorio { get; }
    public BusEnMemoria Bus { get; }
    public GrafoDistribucion Grafo { get; }
    public GestorRespuestasPendientes Gestor { get; }
    public ParticipanteReservas Participante { get; }
    public CoordinadorReservas Coordinador { get; }
    public ProcesadorMensajesSede Procesador { get; }
    public ServicioInventario Inventario { get; }
    public ServicioPedidos Pedidos { get; }
    public ServicioEntregas Entregas { get; }
    public ServicioEstadisticas Estadisticas { get; }
    public RepositorioEstadisticasGlobalesJson RepositorioEstadisticas { get; }
    public ServicioEstadisticasGlobales Globales { get; }
    public SincronizadorEstadisticas Sincronizador { get; }

    /// <summary>Servicio de pedidos con otro coordinador (p. ej. con plazo corto para probar sedes que no responden).</summary>
    public ServicioPedidos CrearServicioPedidos(CoordinadorReservas coordinador) =>
        new(Repositorio, Grafo, Inventario, coordinador, NullLogger<ServicioPedidos>.Instance);

    public int Cantidad(string producto) => Repositorio.ObtenerItem(producto).Cantidad;
    public int Reservada(string producto) => Repositorio.ObtenerItem(producto).CantidadReservada;
    public int Disponible(string producto) => Repositorio.ObtenerItem(producto).Disponible;
}

/// <summary>
/// Varias sedes conectadas por una <see cref="RedEnMemoria"/> sobre la red oficial (LIB, ALA, SJO, LIM).
/// Semilla: P001 (arroz), P002 (café), P003 (pan bon); SJO, ALA y LIM tienen P001=10 y P002=5; solo LIM tiene
/// P003=4. LIB no tiene semilla (inventario vacío).
/// </summary>
internal sealed class EntornoSedes : IDisposable
{
    /// <summary>
    /// Plazo normal (como en producción). Las respuestas en memoria llegan en milisegundos, pero incluyen escrituras a
    /// disco con vaciado forzado; con muchas pruebas en paralelo un plazo muy corto produciría fallos intermitentes.
    /// </summary>
    public static readonly TimeSpan PlazoNormal = TimeSpan.FromSeconds(5);

    /// <summary>Plazo corto, solo para las pruebas que esperan a propósito que venza.</summary>
    public static readonly TimeSpan PlazoCorto = TimeSpan.FromMilliseconds(300);

    private readonly ArbolAVL<string, SedePrueba> _sedes = new();

    public EntornoSedes()
    {
        Raiz = Path.Combine(Path.GetTempPath(), "convitec-pruebas", Guid.NewGuid().ToString("N"));
        string semilla = Path.Combine(Raiz, "seed");
        Directory.CreateDirectory(Path.Combine(semilla, "inventarios"));
        File.WriteAllText(Path.Combine(semilla, "catalogo.json"), """
            { "productos": [
              { "codigo": "P001", "nombre": "Arroz", "categoria": "Granos", "precio": 1350 },
              { "codigo": "P002", "nombre": "Café", "categoria": "Abarrotes", "precio": 3200 },
              { "codigo": "P003", "nombre": "Pan bon", "categoria": "Panadería", "precio": 1800 } ] }
            """, Encoding.UTF8);
        foreach (string sede in new[] { "SJO", "ALA", "LIM" })
        {
            string extra = sede == "LIM" ? ", { \"codigoProducto\": \"P003\", \"cantidad\": 4 }" : string.Empty;
            File.WriteAllText(Path.Combine(semilla, "inventarios", $"inventario-{sede}.json"),
                $$"""{ "sede": "{{sede}}", "existencias": [ { "codigoProducto": "P001", "cantidad": 10 }, { "codigoProducto": "P002", "cantidad": 5 }{{extra}} ] }""",
                Encoding.UTF8);
        }
    }

    public string Raiz { get; }

    public RedEnMemoria Red { get; } = new();

    /// <summary>Red oficial del enunciado, compartida por todas las sedes del entorno.</summary>
    public GrafoDistribucion Grafo { get; } = RedDePrueba.CrearRedOficial();

    /// <summary>Crea (o devuelve) la sede con su bus en la red simulada.</summary>
    public SedePrueba Sede(string codigo, TimeSpan? plazo = null)
    {
        if (_sedes.IntentarBuscar(codigo, out SedePrueba? existente))
        {
            return existente;
        }
        var sede = new SedePrueba(codigo, new RepositorioSedeJson(codigo, Raiz), Red.CrearBus(codigo), plazo ?? PlazoNormal, Grafo);
        _sedes.Insertar(codigo, sede);
        return sede;
    }

    /// <summary>Cada sede creada publica su inventario y pide el de las demás (como al arrancar).</summary>
    public async Task SincronizarTodasAsync()
    {
        foreach (SedePrueba sede in _sedes.ValoresInOrden())
        {
            await sede.Procesador.SincronizarAsync();
        }
    }

    /// <summary>Simula reiniciar una sede: repositorio y servicios nuevos leyendo los mismos archivos.</summary>
    public SedePrueba Reiniciar(string codigo)
    {
        _sedes.Eliminar(codigo);
        var sede = new SedePrueba(codigo, new RepositorioSedeJson(codigo, Raiz), new RedEnMemoria().CrearBus(codigo), PlazoNormal, Grafo);
        _sedes.Insertar(codigo, sede);
        return sede;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Raiz, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

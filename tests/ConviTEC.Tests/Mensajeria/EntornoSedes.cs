using System;
using System.IO;
using System.Text;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Reservas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Persistence;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConviTEC.Tests.Mensajeria;

/// <summary>Una sede completa de prueba: repositorio JSON real (carpeta temporal) + bus simulado + servicios.</summary>
internal sealed class SedePrueba
{
    public SedePrueba(string codigo, RepositorioSedeJson repositorio, BusEnMemoria bus, TimeSpan plazo)
    {
        Codigo = codigo;
        Repositorio = repositorio;
        Bus = bus;
        Gestor = new GestorRespuestasPendientes();
        Participante = new ParticipanteReservas(repositorio, bus, NullLogger<ParticipanteReservas>.Instance);
        Coordinador = new CoordinadorReservas(bus, Participante, Gestor, plazo, NullLogger<CoordinadorReservas>.Instance);
        Procesador = new ProcesadorMensajesSede(repositorio, Participante, Gestor, bus, NullLogger<ProcesadorMensajesSede>.Instance);
        Procesador.Conectar();
    }

    public string Codigo { get; }
    public RepositorioSedeJson Repositorio { get; }
    public BusEnMemoria Bus { get; }
    public GestorRespuestasPendientes Gestor { get; }
    public ParticipanteReservas Participante { get; }
    public CoordinadorReservas Coordinador { get; }
    public ProcesadorMensajesSede Procesador { get; }

    public int Cantidad(string producto) => Repositorio.ObtenerItem(producto).Cantidad;
    public int Reservada(string producto) => Repositorio.ObtenerItem(producto).CantidadReservada;
    public int Disponible(string producto) => Repositorio.ObtenerItem(producto).Disponible;
}

/// <summary>
/// Varias sedes conectadas por una <see cref="RedEnMemoria"/>. Semilla: P001 (arroz), P002 (café), P003 (pan bon);
/// SJO, ALA y LIM tienen P001=10 y P002=5; solo LIM tiene P003=4.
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

    /// <summary>Crea (o devuelve) la sede con su bus en la red simulada.</summary>
    public SedePrueba Sede(string codigo, TimeSpan? plazo = null)
    {
        if (_sedes.IntentarBuscar(codigo, out SedePrueba? existente))
        {
            return existente;
        }
        var sede = new SedePrueba(codigo, new RepositorioSedeJson(codigo, Raiz), Red.CrearBus(codigo), plazo ?? PlazoNormal);
        _sedes.Insertar(codigo, sede);
        return sede;
    }

    /// <summary>Simula reiniciar una sede: repositorio y servicios nuevos leyendo los mismos archivos.</summary>
    public SedePrueba Reiniciar(string codigo)
    {
        _sedes.Eliminar(codigo);
        var sede = new SedePrueba(codigo, new RepositorioSedeJson(codigo, Raiz), new RedEnMemoria().CrearBus(codigo), PlazoNormal);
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

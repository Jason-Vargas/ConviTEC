using System;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Red;
using ConviTEC.Domain.Sedes;
using ConviTEC.Persistence.Dtos;
using ConviTEC.Persistence.Json;

namespace ConviTEC.Persistence.Red;

/// <summary>Red cargada y los problemas encontrados en el archivo.</summary>
public sealed class ResultadoCargaRed
{
    private readonly string[] _advertencias;

    internal ResultadoCargaRed(GrafoDistribucion grafo, string[] advertencias)
    {
        Grafo = grafo;
        _advertencias = advertencias;
    }

    public GrafoDistribucion Grafo { get; }

    /// <summary>Rutas o sedes omitidas por ser inválidas, sedes sin rutas, etc. Vacío si todo cargó bien.</summary>
    public string[] ObtenerAdvertencias()
    {
        var copia = new string[_advertencias.Length];
        for (int i = 0; i < _advertencias.Length; i++)
        {
            copia[i] = _advertencias[i];
        }
        return copia;
    }
}

/// <summary>
/// Construye la <see cref="GrafoDistribucion"/> a partir de <c>data/grafo.json</c>:
/// <code>{ "sedes": [ { "codigo", "nombre", "ubicacionNodo", "ubicacion"?, "latitud"?, "longitud"? } ], "rutas": [ { "id", "origen", "destino", "tiempo" } ] }</code>
/// <list type="bullet">
/// <item>Archivo inexistente, vacío o con JSON inválido → <see cref="ConfiguracionRedInvalidaException"/>
/// (sin red no se puede operar).</item>
/// <item>Rutas inválidas (tiempo ≤ 0, vértices vacíos, origen = destino, Id o conexión duplicados) y sedes
/// inválidas → se omiten y se informan en las advertencias; el resto de la red se carga.</item>
/// <item>Una sede cuyo vértice no aparece en ninguna ruta se agrega como vértice aislado, con advertencia.</item>
/// </list>
/// </summary>
public static class CargadorRedJson
{
    public static ResultadoCargaRed Cargar(string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo))
        {
            throw new ArgumentException("La ruta del archivo de la red es obligatoria.", nameof(rutaArchivo));
        }

        ResultadoLectura<ArchivoRedDto> lectura;
        try
        {
            lectura = ArchivoJson.Leer<ArchivoRedDto>(rutaArchivo);
        }
        catch (ErrorPersistenciaException ex)
        {
            throw new ConfiguracionRedInvalidaException(ex.Message, ex);
        }

        if (lectura.Estado != EstadoLectura.Correcto)
        {
            throw new ConfiguracionRedInvalidaException(
                $"No se pudo cargar la red de distribución desde '{rutaArchivo}': {lectura.Detalle}.");
        }

        ArchivoRedDto archivo = lectura.Contenido!;
        var grafo = new GrafoDistribucion();
        var advertencias = new ListaEnlazada<string>();

        CargarRutas(archivo.Rutas ?? Array.Empty<RutaDto?>(), grafo, advertencias);
        CargarSedes(archivo.Sedes ?? Array.Empty<SedeDto?>(), grafo, advertencias);

        return new ResultadoCargaRed(grafo, advertencias.ToArray());
    }

    private static void CargarRutas(RutaDto?[] rutas, GrafoDistribucion grafo, ListaEnlazada<string> advertencias)
    {
        if (rutas.Length == 0)
        {
            advertencias.AgregarAlFinal("La red no tiene rutas: ningún destino será alcanzable.");
        }

        int posicion = 0;
        foreach (RutaDto? dto in rutas)
        {
            posicion++;
            if (dto is null)
            {
                advertencias.AgregarAlFinal($"Ruta #{posicion}: registro nulo; se omitió.");
                continue;
            }

            try
            {
                grafo.AgregarRuta(new Ruta(dto.Id!, dto.Origen!, dto.Destino!, dto.Tiempo));
            }
            catch (ArgumentException ex) // Incluye ClaveDuplicadaException (Id repetido).
            {
                advertencias.AgregarAlFinal($"Ruta #{posicion} ({dto.Id ?? "sin id"}): {ex.Message} Se omitió.");
            }
        }
    }

    private static void CargarSedes(SedeDto?[] sedes, GrafoDistribucion grafo, ListaEnlazada<string> advertencias)
    {
        if (sedes.Length == 0)
        {
            advertencias.AgregarAlFinal("La red no declara sedes.");
        }

        int posicion = 0;
        foreach (SedeDto? dto in sedes)
        {
            posicion++;
            if (dto is null)
            {
                advertencias.AgregarAlFinal($"Sede #{posicion}: registro nulo; se omitió.");
                continue;
            }

            try
            {
                // Ubicación y coordenadas son opcionales: si las coordenadas son inválidas se ignoran (con advertencia), pero la
                // sede se conserva, porque no afectan a las rutas.
                double? latitud = dto.Latitud;
                double? longitud = dto.Longitud;
                string? errorCoordenadas = Sede.ValidarCoordenadas(latitud, longitud);
                if (errorCoordenadas is not null)
                {
                    advertencias.AgregarAlFinal($"Sede #{posicion} ({dto.Codigo ?? "sin código"}): {errorCoordenadas} Se ignoraron las coordenadas.");
                    latitud = null;
                    longitud = null;
                }

                var sede = new Sede(dto.Codigo!, dto.Nombre!, dto.UbicacionNodo!, dto.Ubicacion, latitud, longitud);
                bool teniaRutas = grafo.ContieneVertice(sede.UbicacionNodo);
                grafo.RegistrarSede(sede);
                if (!teniaRutas)
                {
                    advertencias.AgregarAlFinal(
                        $"La sede {sede.Codigo} está en '{sede.UbicacionNodo}', que no aparece en ninguna ruta: quedó aislada.");
                }
            }
            catch (ArgumentException ex)
            {
                advertencias.AgregarAlFinal($"Sede #{posicion} ({dto.Codigo ?? "sin código"}): {ex.Message} Se omitió.");
            }
        }
    }
}

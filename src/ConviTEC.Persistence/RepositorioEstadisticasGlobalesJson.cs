using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using ConviTEC.Core.Estadisticas;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Persistence.Dtos;
using ConviTEC.Persistence.Json;

namespace ConviTEC.Persistence;

/// <summary>
/// Implementación de <see cref="IRepositorioEstadisticasGlobales"/> sobre <c>{datos}/{SEDE}/estadisticas_global.json</c>,
/// con un <see cref="ArbolAVL{TClave,TValor}"/> por código de sede (igual que <c>inventario_global.json</c>).
/// <para>
/// Carga tolerante: si el archivo no existe se crea vacío; si está vacío o corrupto se renombra a <c>*.corrupto-FECHA</c> y
/// se reinicializa; los registros inválidos o repetidos se omiten (el original se copia a <c>*.omitidos-FECHA</c>). Todo
/// queda en <see cref="ObtenerAdvertenciasCarga"/>; nunca se cae. Escritura atómica (temporal + renombrar) en cada cambio.
/// </para>
/// </summary>
public sealed class RepositorioEstadisticasGlobalesJson : IRepositorioEstadisticasGlobales
{
    public const string NombreArchivo = "estadisticas_global.json";

    private readonly object _candado = new();
    private readonly string _ruta;
    private readonly ArbolAVL<string, EstadisticasSede> _remotas = new();
    private readonly ListaEnlazada<string> _advertencias = new();

    /// <param name="codigoSede">Código de la sede dueña (se normaliza a mayúsculas).</param>
    /// <param name="directorioDatos">Carpeta raíz de datos; el archivo va en <c>{directorioDatos}/{SEDE}/</c>.</param>
    public RepositorioEstadisticasGlobalesJson(string codigoSede, string directorioDatos)
    {
        CodigoSede = RepositorioSedeJson.ValidarCodigoSede(codigoSede);
        if (string.IsNullOrWhiteSpace(directorioDatos))
        {
            throw new ArgumentException("El directorio de datos es obligatorio.", nameof(directorioDatos));
        }
        _ruta = Path.Combine(Path.GetFullPath(directorioDatos), CodigoSede, NombreArchivo);
        Cargar();
    }

    public string CodigoSede { get; }

    public string[] ObtenerAdvertenciasCarga()
    {
        lock (_candado)
        {
            return _advertencias.ToArray();
        }
    }

    public void ActualizarEstadisticasRemotas(EstadisticasSede estadisticas)
    {
        ArgumentNullException.ThrowIfNull(estadisticas);
        if (estadisticas.CodigoSede == CodigoSede)
        {
            throw new ArgumentException(
                $"La sede {CodigoSede} no puede registrarse a sí misma como estadísticas remotas.", nameof(estadisticas));
        }

        lock (_candado)
        {
            bool existia = _remotas.IntentarBuscar(estadisticas.CodigoSede, out EstadisticasSede? anterior);
            _remotas.InsertarOActualizar(estadisticas.CodigoSede, estadisticas);
            try
            {
                Escribir();
            }
            catch (ErrorPersistenciaException)
            {
                // Si no se pudo guardar, la memoria vuelve a lo que había (igual que el inventario global).
                if (existia)
                {
                    _remotas.Actualizar(estadisticas.CodigoSede, anterior!);
                }
                else
                {
                    _remotas.Eliminar(estadisticas.CodigoSede);
                }
                throw;
            }
        }
    }

    public bool IntentarObtenerEstadisticasRemotas(string codigoSede, [MaybeNullWhen(false)] out EstadisticasSede estadisticas)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }
        lock (_candado)
        {
            return _remotas.IntentarBuscar(codigoSede.Trim().ToUpperInvariant(), out estadisticas);
        }
    }

    public EstadisticasSede[] ObtenerEstadisticasRemotas()
    {
        lock (_candado)
        {
            return _remotas.ValoresInOrden();
        }
    }

    // =====================================================================
    // Carga y escritura
    // =====================================================================

    private void Cargar()
    {
        ResultadoLectura<ArchivoEstadisticasGlobalesDto> lectura = ArchivoJson.Leer<ArchivoEstadisticasGlobalesDto>(_ruta);
        switch (lectura.Estado)
        {
            case EstadoLectura.Correcto:
                break;
            case EstadoLectura.NoExiste:
                Escribir();
                return;
            default:
                string? respaldo = ArchivoJson.MoverARespaldo(_ruta, "corrupto");
                string destino = respaldo is null ? "no se pudo respaldar" : $"se respaldó como '{Path.GetFileName(respaldo)}'";
                Advertir($"{NombreArchivo}: {lectura.Detalle}; {destino} y se reinicializó.");
                Escribir();
                return;
        }

        ArchivoEstadisticasGlobalesDto archivo = lectura.Contenido!;
        if (!string.IsNullOrWhiteSpace(archivo.Sede) &&
            !string.Equals(archivo.Sede.Trim(), CodigoSede, StringComparison.OrdinalIgnoreCase))
        {
            Advertir($"{NombreArchivo}: el archivo declara la sede '{archivo.Sede}' pero pertenece a {CodigoSede}.");
        }

        int omitidos = 0;
        int posicion = 0;
        foreach (EstadisticasSedeDto? dto in archivo.Estadisticas ?? Array.Empty<EstadisticasSedeDto?>())
        {
            posicion++;
            try
            {
                if (dto is null || string.IsNullOrWhiteSpace(dto.CodigoSede))
                {
                    throw new ArgumentException("registro nulo o sin código de sede.");
                }
                string sede = dto.CodigoSede.Trim().ToUpperInvariant();
                if (sede == CodigoSede)
                {
                    throw new ArgumentException("corresponde a la propia sede.");
                }
                if (_remotas.ContieneClave(sede))
                {
                    throw new ArgumentException($"La sede '{sede}' está repetida.");
                }

                var carga = new ActualizacionEstadisticasCarga
                {
                    IngresosPorProducto = dto.Ingresos ?? Array.Empty<IngresoProductoPublicadoCarga?>(),
                    PedidosEntregados = dto.Pedidos ?? Array.Empty<PedidoEntregadoPublicadoCarga?>(),
                };
                // Los registros internos inválidos se omiten dentro de Desde (con advertencia); la sede se conserva.
                int antes = _advertencias.Conteo;
                _remotas.Insertar(sede, EstadisticasSede.Desde(sede, dto.FechaActualizacion, carga,
                    mensaje => Advertir($"{NombreArchivo}: {mensaje}")));
                if (_advertencias.Conteo > antes)
                {
                    omitidos++;
                }
            }
            catch (ArgumentException ex)
            {
                omitidos++;
                Advertir($"{NombreArchivo}: las estadísticas #{posicion} son inválidas y se omitieron ({ex.Message}).");
            }
        }

        if (omitidos > 0)
        {
            string? copia = ArchivoJson.CopiarARespaldo(_ruta, "omitidos");
            if (copia is not null)
            {
                Advertir($"{NombreArchivo}: se omitieron registros; el original se conservó en '{Path.GetFileName(copia)}'.");
            }
        }
    }

    /// <summary>Escritura atómica del archivo completo (siempre dentro del candado o durante la construcción).</summary>
    private void Escribir()
    {
        EstadisticasSede[] remotas = _remotas.ValoresInOrden();
        var dtos = new EstadisticasSedeDto[remotas.Length];
        for (int i = 0; i < remotas.Length; i++)
        {
            ActualizacionEstadisticasCarga carga = remotas[i].ACarga();
            dtos[i] = new EstadisticasSedeDto
            {
                CodigoSede = remotas[i].CodigoSede,
                FechaActualizacion = remotas[i].FechaActualizacion,
                Ingresos = carga.IngresosPorProducto,
                Pedidos = carga.PedidosEntregados,
            };
        }
        ArchivoJson.EscribirAtomico(_ruta, new ArchivoEstadisticasGlobalesDto { Sede = CodigoSede, Estadisticas = dtos });
    }

    private void Advertir(string mensaje) => _advertencias.AgregarAlFinal(mensaje);
}

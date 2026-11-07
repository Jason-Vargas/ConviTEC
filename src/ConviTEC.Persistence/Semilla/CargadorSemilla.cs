using System;
using System.IO;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Persistence.Dtos;
using ConviTEC.Persistence.Json;
using ConviTEC.Persistence.Mapeo;

namespace ConviTEC.Persistence.Semilla;

/// <summary>
/// Construye el inventario inicial de una sede a partir de los archivos de semilla:
/// <c>{semilla}/catalogo.json</c> y <c>{semilla}/inventarios/inventario-{SEDE}.json</c>.
/// Nunca lanza por datos inválidos: omite lo que no sirve y lo informa en <c>advertencias</c>.
/// Los archivos de semilla no se modifican ni se respaldan (son de solo lectura).
/// </summary>
internal static class CargadorSemilla
{
    public const string NombreArchivoCatalogo = "catalogo.json";
    public const string NombreCarpetaInventarios = "inventarios";

    public static string RutaInventarioSemilla(string directorioSemilla, string codigoSede) =>
        Path.Combine(directorioSemilla, NombreCarpetaInventarios, $"inventario-{codigoSede}.json");

    public static ItemInventario[] CargarInventarioInicial(string directorioSemilla, string codigoSede,
        ListaEnlazada<string> advertencias)
    {
        ArbolAVL<string, Producto> catalogo = CargarCatalogo(directorioSemilla, advertencias);
        if (catalogo.EstaVacio)
        {
            advertencias.AgregarAlFinal("El catálogo semilla está vacío o no se pudo cargar; el inventario inicia vacío.");
            return Array.Empty<ItemInventario>();
        }

        string rutaInventario = RutaInventarioSemilla(directorioSemilla, codigoSede);
        ResultadoLectura<InventarioSemillaDto> lectura = ArchivoJson.Leer<InventarioSemillaDto>(rutaInventario);
        if (lectura.Estado != EstadoLectura.Correcto)
        {
            advertencias.AgregarAlFinal(
                $"No hay inventario semilla utilizable para la sede {codigoSede} ('{rutaInventario}': {lectura.Detalle}); " +
                "el inventario inicia vacío.");
            return Array.Empty<ItemInventario>();
        }

        InventarioSemillaDto semilla = lectura.Contenido!;
        if (!string.IsNullOrWhiteSpace(semilla.Sede) &&
            !string.Equals(semilla.Sede.Trim(), codigoSede, StringComparison.OrdinalIgnoreCase))
        {
            advertencias.AgregarAlFinal(
                $"El inventario semilla '{rutaInventario}' declara la sede '{semilla.Sede}' en lugar de '{codigoSede}'.");
        }

        var items = new ArbolAVL<string, ItemInventario>();
        int posicion = 0;
        foreach (ExistenciaSemillaDto? existencia in semilla.Existencias ?? Array.Empty<ExistenciaSemillaDto?>())
        {
            posicion++;
            if (existencia is null || string.IsNullOrWhiteSpace(existencia.CodigoProducto))
            {
                advertencias.AgregarAlFinal($"Inventario semilla de {codigoSede}: la existencia #{posicion} no tiene producto; se omitió.");
                continue;
            }

            string codigo = existencia.CodigoProducto.Trim().ToUpperInvariant();
            if (!catalogo.IntentarBuscar(codigo, out Producto? producto))
            {
                advertencias.AgregarAlFinal($"Inventario semilla de {codigoSede}: el producto '{codigo}' no existe en el catálogo; se omitió.");
                continue;
            }
            if (items.ContieneClave(codigo))
            {
                advertencias.AgregarAlFinal($"Inventario semilla de {codigoSede}: el producto '{codigo}' está repetido; se conservó la primera aparición.");
                continue;
            }

            try
            {
                items.Insertar(codigo, new ItemInventario(producto, existencia.Cantidad));
            }
            catch (ArgumentException ex)
            {
                advertencias.AgregarAlFinal($"Inventario semilla de {codigoSede}: el producto '{codigo}' es inválido ({ex.Message}); se omitió.");
            }
        }

        return items.ValoresInOrden();
    }

    private static ArbolAVL<string, Producto> CargarCatalogo(string directorioSemilla, ListaEnlazada<string> advertencias)
    {
        var catalogo = new ArbolAVL<string, Producto>();
        string ruta = Path.Combine(directorioSemilla, NombreArchivoCatalogo);
        ResultadoLectura<CatalogoSemillaDto> lectura = ArchivoJson.Leer<CatalogoSemillaDto>(ruta);
        if (lectura.Estado != EstadoLectura.Correcto)
        {
            advertencias.AgregarAlFinal($"No se pudo cargar el catálogo semilla '{ruta}': {lectura.Detalle}.");
            return catalogo;
        }

        int posicion = 0;
        foreach (ProductoDto? dto in lectura.Contenido!.Productos ?? Array.Empty<ProductoDto?>())
        {
            posicion++;
            try
            {
                Producto producto = MapeadorDtos.AProducto(dto);
                if (!catalogo.IntentarInsertar(producto.Codigo, producto))
                {
                    advertencias.AgregarAlFinal($"Catálogo semilla: el código '{producto.Codigo}' está repetido; se conservó la primera aparición.");
                }
            }
            catch (ArgumentException ex)
            {
                advertencias.AgregarAlFinal($"Catálogo semilla: el producto #{posicion} es inválido ({ex.Message}); se omitió.");
            }
        }
        return catalogo;
    }
}

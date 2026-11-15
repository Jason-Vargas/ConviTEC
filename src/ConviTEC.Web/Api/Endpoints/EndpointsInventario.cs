using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Web.Api.Dtos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Web.Api.Endpoints;

/// <summary>Inventario local y catálogo global: GET /api/inventario/local, POST /api/inventario/agregar, GET /api/catalogo/global.</summary>
public static class EndpointsInventario
{
    public static void Mapear(IEndpointRouteBuilder rutas)
    {
        rutas.MapGet("/api/inventario/local", (ServicioInventario inventario) =>
            Results.Ok(MapeadorDtos.Items(inventario.ConsultarInventarioLocal())));

        rutas.MapPost("/api/inventario/agregar", AgregarAsync);

        rutas.MapGet("/api/catalogo/global", (ServicioInventario inventario, GrafoDistribucion red) =>
        {
            // Mismo orden (por código de sede) que DisponibilidadProducto.ObtenerPorSede: columnas = celdas.
            SedeDto[] sedes = MapeadorDtos.Convertir(red.ObtenerSedes(), MapeadorDtos.Sede);
            ProductoGlobalDto[] productos = MapeadorDtos.Convertir(inventario.ObtenerCatalogoGlobal(), MapeadorDtos.ProductoGlobal);
            return Results.Ok(new CatalogoGlobalDto(DateTime.Now, sedes, productos));
        });
    }

    /// <summary>
    /// Agrega unidades a un producto conocido (si la sede no lo tenía, lo registra con los datos del catálogo global) o,
    /// si el código no existe en ninguna sede, registra el producto nuevo con nombre, categoría y precio.
    /// </summary>
    private static async Task<IResult> AgregarAsync(SolicitudAgregarUnidadesDto? solicitud, ServicioInventario inventario,
        CancellationToken cancelacion)
    {
        if (solicitud is null)
        {
            throw new SolicitudInvalidaException("Falta el cuerpo de la solicitud: { codigoProducto, unidades }.");
        }

        var errores = new ListaEnlazada<string>();
        if (string.IsNullOrWhiteSpace(solicitud.CodigoProducto))
        {
            errores.AgregarAlFinal("Indique el código del producto.");
        }
        if (solicitud.Unidades is null)
        {
            errores.AgregarAlFinal("Indique cuántas unidades agregar.");
        }
        else if (solicitud.Unidades <= 0)
        {
            errores.AgregarAlFinal("Las unidades a agregar deben ser mayores que cero.");
        }
        if (!errores.EstaVacia)
        {
            throw new SolicitudInvalidaException("No se pudieron agregar las unidades.", errores.ToArray());
        }

        string codigo = solicitud.CodigoProducto!.Trim().ToUpperInvariant();
        int unidades = solicitud.Unidades!.Value;
        bool estabaEnLaSede = TieneLocalmente(inventario, codigo);

        ItemInventario item;
        bool productoNuevo;
        if (estabaEnLaSede || inventario.IntentarObtenerDisponibilidad(codigo, out _))
        {
            item = await inventario.AgregarUnidadesAsync(codigo, unidades, cancelacion);
            productoNuevo = false;
        }
        else
        {
            item = await inventario.RegistrarProductoNuevoAsync(CrearProductoNuevo(codigo, solicitud), unidades, cancelacion);
            productoNuevo = true;
        }

        string mensaje = productoNuevo
            ? $"Producto nuevo {item.CodigoProducto} ({item.Producto.Nombre}) registrado con {unidades} unidad(es)."
            : estabaEnLaSede
                ? $"Se agregaron {unidades} unidad(es) de {item.CodigoProducto} ({item.Producto.Nombre}). Disponible: {item.Disponible}."
                : $"{item.CodigoProducto} ({item.Producto.Nombre}) se registró en esta sede con {unidades} unidad(es), con los datos del catálogo global.";
        return Results.Ok(new ResultadoAgregarDto(mensaje, productoNuevo, MapeadorDtos.Item(item)));
    }

    private static bool TieneLocalmente(ServicioInventario inventario, string codigo)
    {
        foreach (ItemInventario item in inventario.ConsultarInventarioLocal())
        {
            if (item.CodigoProducto == codigo)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Exige los datos de un producto que no existe en ninguna sede; el dominio valida el resto (precio ≥ 0, etc.).</summary>
    private static Producto CrearProductoNuevo(string codigo, SolicitudAgregarUnidadesDto solicitud)
    {
        var faltantes = new ListaEnlazada<string>();
        if (string.IsNullOrWhiteSpace(solicitud.Nombre))
        {
            faltantes.AgregarAlFinal("Indique el nombre del producto.");
        }
        if (string.IsNullOrWhiteSpace(solicitud.Categoria))
        {
            faltantes.AgregarAlFinal("Indique la categoría del producto.");
        }
        if (solicitud.Precio is null)
        {
            faltantes.AgregarAlFinal("Indique el precio del producto.");
        }
        if (!faltantes.EstaVacia)
        {
            throw new SolicitudInvalidaException(
                $"El producto '{codigo}' no existe en el catálogo de ninguna sede. Para registrarlo como nuevo complete sus datos.",
                faltantes.ToArray());
        }
        return new Producto(codigo, solicitud.Nombre!, solicitud.Descripcion, solicitud.Categoria!, solicitud.Precio!.Value);
    }
}

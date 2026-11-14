using System.Diagnostics.CodeAnalysis;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;

namespace ConviTEC.Core.Persistencia;

/// <summary>
/// Almacenamiento local de UNA sede: inventario propio, pedidos, ventas e inventario global
/// (lo que la sede sabe de las demás). Core define el contrato; ConviTEC.Persistence lo implementa.
/// <para>
/// Cada operación que modifica datos se persiste de inmediato. Si la escritura falla se lanza
/// <see cref="ErrorPersistenciaException"/> y el cambio en memoria se revierte.
/// </para>
/// <para>
/// Los objetos devueltos son las instancias vivas: si un servicio modifica uno (p. ej.
/// <c>item.Reservar(3)</c> o <c>pedido.Confirmar()</c>) debe llamar luego al método Guardar/Actualizar
/// correspondiente para que el cambio quede en disco.
/// </para>
/// Las implementaciones deben ser seguras ante llamadas concurrentes (API + consumidores de mensajería).
/// </summary>
public interface IRepositorioSede
{
    /// <summary>Código de la sede dueña de este almacenamiento.</summary>
    string CodigoSede { get; }

    /// <summary>
    /// Problemas encontrados al cargar (archivos corruptos respaldados, registros inválidos omitidos,
    /// semilla incompleta...). Vacío si todo cargó correctamente.
    /// </summary>
    string[] ObtenerAdvertenciasCarga();

    // ---------------- Inventario local ----------------

    /// <summary>Ítems del inventario local ordenados por código de producto.</summary>
    ItemInventario[] ObtenerInventario();

    bool IntentarObtenerItem(string codigoProducto, [MaybeNullWhen(false)] out ItemInventario item);

    /// <summary>Lanza <c>ElementoNoEncontradoException</c> si el producto no está en el inventario local.</summary>
    ItemInventario ObtenerItem(string codigoProducto);

    /// <summary>Inserta o reemplaza un ítem (por código de producto) y persiste.</summary>
    void GuardarItem(ItemInventario item);

    /// <summary>Inserta o reemplaza varios ítems con una sola escritura (útil para reservas de varias líneas).</summary>
    void GuardarItems(ItemInventario[] items);

    /// <summary>Elimina un producto del inventario local. Devuelve false si no existía.</summary>
    bool EliminarItem(string codigoProducto);

    // ---------------- Pedidos ----------------

    /// <summary>Genera y reserva el siguiente Id de pedido de esta sede (p. ej. "SJO-0007"). El consecutivo se persiste.</summary>
    string GenerarIdPedido();

    /// <summary>Agrega un pedido nuevo. Lanza <c>ClaveDuplicadaException</c> si el Id ya existe.</summary>
    void AgregarPedido(Pedido pedido);

    /// <summary>Reemplaza un pedido existente. Lanza <c>ElementoNoEncontradoException</c> si no existe.</summary>
    void ActualizarPedido(Pedido pedido);

    bool IntentarObtenerPedido(string idPedido, [MaybeNullWhen(false)] out Pedido pedido);

    /// <summary>Lanza <c>ElementoNoEncontradoException</c> si el pedido no existe.</summary>
    Pedido ObtenerPedido(string idPedido);

    /// <summary>Pedidos ordenados por Id.</summary>
    Pedido[] ObtenerPedidos();

    // ---------------- Ventas ----------------

    /// <summary>Registra una venta. Lanza <c>ClaveDuplicadaException</c> si ya hay una venta del mismo pedido.</summary>
    void RegistrarVenta(Venta venta);

    /// <summary>Ventas en el orden en que se registraron.</summary>
    Venta[] ObtenerVentas();

    // ---------------- Inventario global (otras sedes) ----------------

    /// <summary>
    /// Inserta o reemplaza la instantánea de otra sede. Lanza ArgumentException si es la propia sede.
    /// </summary>
    void ActualizarInventarioRemoto(InventarioRemoto inventario);

    bool IntentarObtenerInventarioRemoto(string codigoSede, [MaybeNullWhen(false)] out InventarioRemoto inventario);

    /// <summary>Instantáneas conocidas, ordenadas por código de sede.</summary>
    InventarioRemoto[] ObtenerInventariosRemotos();
}

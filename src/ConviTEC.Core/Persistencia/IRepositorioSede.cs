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

    // ---------------- Reservas (protocolo de dos fases) e idempotencia ----------------
    // Se guardan en el mismo archivo que las existencias para que cada operación sea UNA escritura atómica.

    bool IntentarObtenerReserva(string idPedido, [MaybeNullWhen(false)] out ReservaInventario reserva);

    /// <summary>Reservas ordenadas por Id de pedido (incluye confirmadas, liberadas y lápidas).</summary>
    ReservaInventario[] ObtenerReservas();

    /// <summary>Indica si ya se aplicó un mensaje con ese Id (se recuerdan los más recientes).</summary>
    bool FueMensajeProcesado(string idMensaje);

    /// <summary>Marca un mensaje como procesado sin otros cambios (p. ej. una solicitud rechazada). Persiste.</summary>
    void RegistrarMensajeProcesado(string idMensaje);

    /// <summary>
    /// Guarda en UNA sola escritura: los ítems modificados (reemplazo por código), la reserva (inserta o reemplaza
    /// por Id de pedido) y, opcionalmente, el Id del mensaje procesado. Si la escritura falla, revierte todo en memoria.
    /// </summary>
    void GuardarOperacionReserva(ItemInventario[] itemsModificados, ReservaInventario reserva, string? idMensajeProcesado);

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

    /// <summary>Pedidos ordenados por Id (el historial: todos los estados).</summary>
    Pedido[] ObtenerPedidos();

    /// <summary>
    /// Pedidos en PendienteEntrega (de cualquier sede receptora que guarde este repositorio) en ORDEN DE CREACIÓN: del más
    /// antiguo al más nuevo (empate por Id). Sale de un índice propio en memoria que se mantiene al confirmar, cancelar y
    /// entregar, y se reconstruye al cargar; no se guarda aparte en disco (la fuente de verdad es pedidos.json).
    /// </summary>
    Pedido[] ObtenerPedidosPendientes();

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

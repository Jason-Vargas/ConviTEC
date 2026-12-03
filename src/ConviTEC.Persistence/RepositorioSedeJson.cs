using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using ConviTEC.Core.Persistencia;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Persistence.Dtos;
using ConviTEC.Persistence.Json;
using ConviTEC.Persistence.Mapeo;
using ConviTEC.Persistence.Semilla;

namespace ConviTEC.Persistence;

/// <summary>
/// Implementación de <see cref="IRepositorioSede"/> sobre archivos JSON locales en <c>{datos}/{SEDE}/</c>:
/// <list type="bullet">
/// <item><c>inventario.json</c> → <see cref="ArbolAVL{TClave,TValor}"/> por código de producto.</item>
/// <item><c>pedidos.json</c> → <see cref="ArbolAVL{TClave,TValor}"/> por Id (búsqueda O(log n) al actualizar estados).</item>
/// <item><c>ventas.json</c> → <see cref="ListaEnlazada{T}"/> (solo se agregan al final y se recorren para estadísticas).</item>
/// <item><c>inventario_global.json</c> → <see cref="ArbolAVL{TClave,TValor}"/> por código de sede.</item>
/// </list>
/// <para>
/// Carga: si un archivo no existe se inicializa (inventario desde la semilla, el resto vacío). Si está vacío o
/// corrupto se renombra a <c>*.corrupto-FECHA</c>, se registra una advertencia y se reinicializa: la aplicación
/// nunca se cae por un archivo dañado. Si solo algunos registros son inválidos, se omiten esos registros y se
/// guarda una copia del archivo original (<c>*.omitidos-FECHA</c>) antes de que se sobrescriba.
/// </para>
/// <para>
/// Escritura: después de cada operación que modifica datos, con escritura segura (temporal + renombrar).
/// Todas las operaciones públicas están protegidas con un candado (API y mensajería concurrentes).
/// </para>
/// </summary>
public sealed class RepositorioSedeJson : IRepositorioSede
{
    public const string NombreArchivoInventario = "inventario.json";
    public const string NombreArchivoPedidos = "pedidos.json";
    public const string NombreArchivoVentas = "ventas.json";
    public const string NombreArchivoInventarioGlobal = "inventario_global.json";
    public const string NombreCarpetaSemilla = "seed";

    private readonly object _candado = new();
    private readonly string _directorioSede;
    private readonly string _directorioSemilla;

    private readonly ArbolAVL<string, ItemInventario> _inventario = new();
    private readonly ArbolAVL<string, Pedido> _pedidos = new();

    // Índice derivado (no se guarda en disco): los pedidos PendienteEntrega por orden de creación. Clave = ticks de la
    // fecha de creación (19 dígitos) + "|" + Id, así el recorrido in-orden del AVL es del más antiguo al más nuevo.
    // Se eligió un AVL y no una Cola porque las entregas siguen el orden del recorrido (destino más cercano), no el de
    // llegada: hay que sacar pedidos del medio, y el AVL lo hace en O(log n) conservando el orden.
    private readonly ArbolAVL<string, Pedido> _pendientes = new();
    private readonly ListaEnlazada<Venta> _ventas = new();
    private readonly ArbolAVL<string, InventarioRemoto> _inventariosRemotos = new();
    private readonly ListaEnlazada<string> _advertencias = new();
    private int _ultimoConsecutivoPedido;

    // Reservas por Id de pedido y memoria de mensajes ya aplicados (idempotencia). Se guardan en inventario.json.
    private readonly ArbolAVL<string, ReservaInventario> _reservas = new();
    private readonly ArbolAVL<string, bool> _mensajesProcesados = new();   // búsqueda O(log n)
    private readonly ListaEnlazada<string> _ordenMensajes = new();          // orden de llegada (para descartar los más viejos)

    /// <summary>
    /// Cantidad máxima de Ids de mensaje recordados. Un duplicado llega, en la práctica, segundos después del
    /// original (reintento o reentrega de RabbitMQ); recordar los últimos miles basta y evita que el archivo crezca sin límite.
    /// </summary>
    public const int MaximoMensajesProcesados = 5000;

    /// <param name="codigoSede">Código de la sede (letras, dígitos, '-' o '_'). Se normaliza a mayúsculas.</param>
    /// <param name="directorioDatos">Carpeta raíz de datos; los archivos de la sede van en <c>{directorioDatos}/{SEDE}/</c>.</param>
    /// <param name="directorioSemilla">Carpeta de la semilla; por defecto <c>{directorioDatos}/seed</c>.</param>
    public RepositorioSedeJson(string codigoSede, string directorioDatos, string? directorioSemilla = null)
    {
        CodigoSede = ValidarCodigoSede(codigoSede);
        if (string.IsNullOrWhiteSpace(directorioDatos))
        {
            throw new ArgumentException("El directorio de datos es obligatorio.", nameof(directorioDatos));
        }

        string raiz = Path.GetFullPath(directorioDatos);
        _directorioSede = Path.Combine(raiz, CodigoSede);
        _directorioSemilla = string.IsNullOrWhiteSpace(directorioSemilla)
            ? Path.Combine(raiz, NombreCarpetaSemilla)
            : Path.GetFullPath(directorioSemilla);

        try
        {
            Directory.CreateDirectory(_directorioSede);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ErrorPersistenciaException($"No se pudo crear el directorio de la sede '{_directorioSede}': {ex.Message}", ex);
        }

        CargarInventario();
        CargarPedidos();
        CargarVentas();
        CargarInventarioGlobal();
    }

    public string CodigoSede { get; }

    /// <summary>Carpeta donde se guardan los archivos de esta sede.</summary>
    public string DirectorioSede => _directorioSede;

    public string[] ObtenerAdvertenciasCarga()
    {
        lock (_candado)
        {
            return _advertencias.ToArray();
        }
    }

    // =====================================================================
    // Inventario local
    // =====================================================================

    public ItemInventario[] ObtenerInventario()
    {
        lock (_candado)
        {
            return _inventario.ValoresInOrden();
        }
    }

    public bool IntentarObtenerItem(string codigoProducto, [MaybeNullWhen(false)] out ItemInventario item)
    {
        string codigo = NormalizarCodigo(codigoProducto, nameof(codigoProducto));
        lock (_candado)
        {
            return _inventario.IntentarBuscar(codigo, out item);
        }
    }

    public ItemInventario ObtenerItem(string codigoProducto)
    {
        if (IntentarObtenerItem(codigoProducto, out ItemInventario? item))
        {
            return item;
        }
        throw new ElementoNoEncontradoException(
            $"El producto '{codigoProducto}' no está en el inventario de la sede {CodigoSede}.");
    }

    public void GuardarItem(ItemInventario item)
    {
        ArgumentNullException.ThrowIfNull(item);
        GuardarItems(new[] { item });
    }

    public void GuardarItems(ItemInventario[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] is null)
            {
                throw new ArgumentException($"El ítem en la posición {i} es nulo.", nameof(items));
            }
        }

        lock (_candado)
        {
            // Se recuerdan los valores anteriores para revertir si la escritura falla.
            var anteriores = new ItemInventario?[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                _inventario.IntentarBuscar(items[i].CodigoProducto, out anteriores[i]);
                _inventario.InsertarOActualizar(items[i].CodigoProducto, items[i]);
            }

            try
            {
                EscribirInventario();
            }
            catch (ErrorPersistenciaException)
            {
                for (int i = items.Length - 1; i >= 0; i--)
                {
                    if (anteriores[i] is null)
                    {
                        _inventario.Eliminar(items[i].CodigoProducto);
                    }
                    else
                    {
                        _inventario.Actualizar(items[i].CodigoProducto, anteriores[i]!);
                    }
                }
                throw;
            }
        }
    }

    public bool EliminarItem(string codigoProducto)
    {
        string codigo = NormalizarCodigo(codigoProducto, nameof(codigoProducto));
        lock (_candado)
        {
            if (!_inventario.IntentarBuscar(codigo, out ItemInventario? anterior))
            {
                return false;
            }

            _inventario.Eliminar(codigo);
            try
            {
                EscribirInventario();
            }
            catch (ErrorPersistenciaException)
            {
                _inventario.Insertar(codigo, anterior);
                throw;
            }
            return true;
        }
    }

    // =====================================================================
    // Reservas e idempotencia
    // =====================================================================

    public bool IntentarObtenerReserva(string idPedido, [MaybeNullWhen(false)] out ReservaInventario reserva)
    {
        string id = NormalizarCodigo(idPedido, nameof(idPedido));
        lock (_candado)
        {
            return _reservas.IntentarBuscar(id, out reserva);
        }
    }

    public ReservaInventario[] ObtenerReservas()
    {
        lock (_candado)
        {
            return _reservas.ValoresInOrden();
        }
    }

    public bool FueMensajeProcesado(string idMensaje)
    {
        if (string.IsNullOrWhiteSpace(idMensaje))
        {
            throw new ArgumentException("El Id del mensaje es obligatorio.", nameof(idMensaje));
        }
        lock (_candado)
        {
            return _mensajesProcesados.ContieneClave(idMensaje.Trim());
        }
    }

    public void RegistrarMensajeProcesado(string idMensaje)
    {
        if (string.IsNullOrWhiteSpace(idMensaje))
        {
            throw new ArgumentException("El Id del mensaje es obligatorio.", nameof(idMensaje));
        }
        lock (_candado)
        {
            (bool agregado, string? expulsado) = RecordarMensaje(idMensaje.Trim());
            if (!agregado)
            {
                return;
            }
            try
            {
                EscribirInventario();
            }
            catch (ErrorPersistenciaException)
            {
                OlvidarUltimoMensaje(expulsado);
                throw;
            }
        }
    }

    public void GuardarOperacionReserva(ItemInventario[] itemsModificados, ReservaInventario reserva, string? idMensajeProcesado)
    {
        ArgumentNullException.ThrowIfNull(itemsModificados);
        ArgumentNullException.ThrowIfNull(reserva);
        for (int i = 0; i < itemsModificados.Length; i++)
        {
            if (itemsModificados[i] is null)
            {
                throw new ArgumentException($"El ítem en la posición {i} es nulo.", nameof(itemsModificados));
            }
        }

        lock (_candado)
        {
            // 1. Aplicar en memoria recordando lo anterior.
            var itemsAnteriores = new ItemInventario?[itemsModificados.Length];
            for (int i = 0; i < itemsModificados.Length; i++)
            {
                _inventario.IntentarBuscar(itemsModificados[i].CodigoProducto, out itemsAnteriores[i]);
                _inventario.InsertarOActualizar(itemsModificados[i].CodigoProducto, itemsModificados[i]);
            }

            bool habiaReserva = _reservas.IntentarBuscar(reserva.IdPedido, out ReservaInventario? reservaAnterior);
            _reservas.InsertarOActualizar(reserva.IdPedido, reserva);

            bool mensajeAgregado = false;
            string? mensajeExpulsado = null;
            if (!string.IsNullOrWhiteSpace(idMensajeProcesado))
            {
                (mensajeAgregado, mensajeExpulsado) = RecordarMensaje(idMensajeProcesado.Trim());
            }

            // 2. Una sola escritura; si falla, se revierte todo.
            try
            {
                EscribirInventario();
            }
            catch (ErrorPersistenciaException)
            {
                if (mensajeAgregado)
                {
                    OlvidarUltimoMensaje(mensajeExpulsado);
                }
                if (habiaReserva)
                {
                    _reservas.Actualizar(reserva.IdPedido, reservaAnterior!);
                }
                else
                {
                    _reservas.Eliminar(reserva.IdPedido);
                }
                for (int i = itemsModificados.Length - 1; i >= 0; i--)
                {
                    if (itemsAnteriores[i] is null)
                    {
                        _inventario.Eliminar(itemsModificados[i].CodigoProducto);
                    }
                    else
                    {
                        _inventario.Actualizar(itemsModificados[i].CodigoProducto, itemsAnteriores[i]!);
                    }
                }
                throw;
            }
        }
    }

    /// <summary>Agrega un Id a la memoria de procesados; si se supera el máximo, descarta el más viejo.</summary>
    private (bool Agregado, string? Expulsado) RecordarMensaje(string idMensaje)
    {
        if (!_mensajesProcesados.IntentarInsertar(idMensaje, true))
        {
            return (false, null);
        }
        _ordenMensajes.AgregarAlFinal(idMensaje);

        string? expulsado = null;
        if (_ordenMensajes.Conteo > MaximoMensajesProcesados)
        {
            expulsado = _ordenMensajes.EliminarEn(0);
            _mensajesProcesados.Eliminar(expulsado);
        }
        return (true, expulsado);
    }

    /// <summary>Deshace el último <see cref="RecordarMensaje"/> (solo se usa al revertir una escritura fallida).</summary>
    private void OlvidarUltimoMensaje(string? expulsado)
    {
        string ultimo = _ordenMensajes.EliminarEn(_ordenMensajes.Conteo - 1);
        _mensajesProcesados.Eliminar(ultimo);
        if (expulsado is not null)
        {
            _ordenMensajes.AgregarAlInicio(expulsado);
            _mensajesProcesados.Insertar(expulsado, true);
        }
    }

    // =====================================================================
    // Pedidos
    // =====================================================================

    public string GenerarIdPedido()
    {
        lock (_candado)
        {
            _ultimoConsecutivoPedido++;
            try
            {
                EscribirPedidos();
            }
            catch (ErrorPersistenciaException)
            {
                _ultimoConsecutivoPedido--;
                throw;
            }
            return FormatearIdPedido(_ultimoConsecutivoPedido);
        }
    }

    public void AgregarPedido(Pedido pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        lock (_candado)
        {
            _pedidos.Insertar(pedido.Id, pedido); // Lanza ClaveDuplicadaException si el Id ya existe.
            bool estabaPendiente = SincronizarPendiente(pedido);

            // Si el Id es de esta sede con un consecutivo mayor al conocido, se avanza el contador
            // para que GenerarIdPedido nunca repita un Id existente.
            int consecutivoAnterior = _ultimoConsecutivoPedido;
            int consecutivo = ExtraerConsecutivoPropio(pedido.Id);
            if (consecutivo > _ultimoConsecutivoPedido)
            {
                _ultimoConsecutivoPedido = consecutivo;
            }

            try
            {
                EscribirPedidos();
            }
            catch (ErrorPersistenciaException)
            {
                _pedidos.Eliminar(pedido.Id);
                RestaurarPendiente(pedido, estabaPendiente);
                _ultimoConsecutivoPedido = consecutivoAnterior;
                throw;
            }
        }
    }

    public void ActualizarPedido(Pedido pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        lock (_candado)
        {
            if (!_pedidos.IntentarBuscar(pedido.Id, out Pedido? anterior))
            {
                throw new ElementoNoEncontradoException(
                    $"No existe el pedido '{pedido.Id}' en la sede {CodigoSede}; use AgregarPedido para registrarlo.");
            }

            _pedidos.Actualizar(pedido.Id, pedido);
            bool estabaPendiente = SincronizarPendiente(pedido);
            try
            {
                EscribirPedidos();
            }
            catch (ErrorPersistenciaException)
            {
                _pedidos.Actualizar(pedido.Id, anterior);
                RestaurarPendiente(pedido, estabaPendiente);
                throw;
            }
        }
    }

    public bool IntentarObtenerPedido(string idPedido, [MaybeNullWhen(false)] out Pedido pedido)
    {
        string id = NormalizarCodigo(idPedido, nameof(idPedido));
        lock (_candado)
        {
            return _pedidos.IntentarBuscar(id, out pedido);
        }
    }

    public Pedido ObtenerPedido(string idPedido)
    {
        if (IntentarObtenerPedido(idPedido, out Pedido? pedido))
        {
            return pedido;
        }
        throw new ElementoNoEncontradoException($"No existe el pedido '{idPedido}' en la sede {CodigoSede}.");
    }

    public Pedido[] ObtenerPedidosPendientes()
    {
        lock (_candado)
        {
            return _pendientes.ValoresInOrden();
        }
    }

    public Pedido[] ObtenerPedidos()
    {
        lock (_candado)
        {
            return _pedidos.ValoresInOrden();
        }
    }

    // =====================================================================
    // Ventas
    // =====================================================================

    public void RegistrarVenta(Venta venta)
    {
        ArgumentNullException.ThrowIfNull(venta);
        lock (_candado)
        {
            string idPedido = venta.IdPedido;
            if (_ventas.Contiene(v => v.IdPedido == idPedido))
            {
                throw new ClaveDuplicadaException(idPedido);
            }

            _ventas.AgregarAlFinal(venta);
            try
            {
                EscribirVentas();
            }
            catch (ErrorPersistenciaException)
            {
                _ventas.EliminarEn(_ventas.Conteo - 1);
                throw;
            }
        }
    }

    public Venta[] ObtenerVentas()
    {
        lock (_candado)
        {
            return _ventas.ToArray();
        }
    }

    // =====================================================================
    // Inventario global
    // =====================================================================

    public void ActualizarInventarioRemoto(InventarioRemoto inventario)
    {
        ArgumentNullException.ThrowIfNull(inventario);
        if (inventario.CodigoSede == CodigoSede)
        {
            throw new ArgumentException(
                $"La sede {CodigoSede} no puede registrarse a sí misma como inventario remoto.", nameof(inventario));
        }

        lock (_candado)
        {
            bool existia = _inventariosRemotos.IntentarBuscar(inventario.CodigoSede, out InventarioRemoto? anterior);
            _inventariosRemotos.InsertarOActualizar(inventario.CodigoSede, inventario);
            try
            {
                EscribirInventarioGlobal();
            }
            catch (ErrorPersistenciaException)
            {
                if (existia)
                {
                    _inventariosRemotos.Actualizar(inventario.CodigoSede, anterior!);
                }
                else
                {
                    _inventariosRemotos.Eliminar(inventario.CodigoSede);
                }
                throw;
            }
        }
    }

    public bool IntentarObtenerInventarioRemoto(string codigoSede, [MaybeNullWhen(false)] out InventarioRemoto inventario)
    {
        string codigo = NormalizarCodigo(codigoSede, nameof(codigoSede));
        lock (_candado)
        {
            return _inventariosRemotos.IntentarBuscar(codigo, out inventario);
        }
    }

    public InventarioRemoto[] ObtenerInventariosRemotos()
    {
        lock (_candado)
        {
            return _inventariosRemotos.ValoresInOrden();
        }
    }

    // =====================================================================
    // Carga
    // =====================================================================

    private void CargarInventario()
    {
        string nombre = NombreArchivoInventario;
        ArchivoInventarioDto? archivo = LeerArchivoDeSede<ArchivoInventarioDto>(nombre);
        if (archivo is null)
        {
            foreach (ItemInventario item in CargadorSemilla.CargarInventarioInicial(_directorioSemilla, CodigoSede, _advertencias))
            {
                _inventario.Insertar(item.CodigoProducto, item);
            }
            EscribirInventario();
            return;
        }

        VerificarSedeDeclarada(archivo.Sede, nombre);
        int omitidos = 0;
        int posicion = 0;
        foreach (ItemInventarioDto? dto in archivo.Items ?? Array.Empty<ItemInventarioDto?>())
        {
            posicion++;
            try
            {
                ItemInventario item = MapeadorDtos.AItemInventario(dto ?? throw new ArgumentException("Registro nulo."));
                if (!_inventario.IntentarInsertar(item.CodigoProducto, item))
                {
                    throw new ArgumentException($"El producto '{item.CodigoProducto}' está repetido.");
                }
            }
            catch (ArgumentException ex)
            {
                omitidos++;
                Advertir($"{nombre}: el ítem #{posicion} es inválido y se omitió ({ex.Message}).");
            }
        }

        posicion = 0;
        foreach (ReservaDto? dto in archivo.Reservas ?? Array.Empty<ReservaDto?>())
        {
            posicion++;
            try
            {
                ReservaInventario reserva = MapeadorDtos.AReserva(dto ?? throw new ArgumentException("Registro nulo."));
                if (!_reservas.IntentarInsertar(reserva.IdPedido, reserva))
                {
                    throw new ArgumentException($"Hay dos reservas del pedido '{reserva.IdPedido}'.");
                }
            }
            catch (ArgumentException ex)
            {
                omitidos++;
                Advertir($"{nombre}: la reserva #{posicion} es inválida y se omitió ({ex.Message}).");
            }
        }

        foreach (string? idMensaje in archivo.MensajesProcesados ?? Array.Empty<string?>())
        {
            if (!string.IsNullOrWhiteSpace(idMensaje))
            {
                RecordarMensaje(idMensaje.Trim());
            }
        }

        ConservarOriginalSiHuboOmitidos(nombre, omitidos);
    }

    private void CargarPedidos()
    {
        string nombre = NombreArchivoPedidos;
        ArchivoPedidosDto? archivo = LeerArchivoDeSede<ArchivoPedidosDto>(nombre);
        if (archivo is null)
        {
            EscribirPedidos();
            return;
        }

        VerificarSedeDeclarada(archivo.Sede, nombre);
        int maximoConsecutivo = archivo.UltimoConsecutivo > 0 ? archivo.UltimoConsecutivo : 0;
        int omitidos = 0;
        int posicion = 0;
        foreach (PedidoDto? dto in archivo.Pedidos ?? Array.Empty<PedidoDto?>())
        {
            posicion++;
            try
            {
                Pedido pedido = MapeadorDtos.APedido(dto ?? throw new ArgumentException("Registro nulo."));
                if (!_pedidos.IntentarInsertar(pedido.Id, pedido))
                {
                    throw new ArgumentException($"El Id '{pedido.Id}' está repetido.");
                }
                SincronizarPendiente(pedido); // Reconstruye el índice de pendientes al cargar.

                int consecutivo = ExtraerConsecutivoPropio(pedido.Id);
                if (consecutivo > maximoConsecutivo)
                {
                    maximoConsecutivo = consecutivo;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                omitidos++;
                Advertir($"{nombre}: el pedido #{posicion} es inválido y se omitió ({ex.Message}).");
            }
        }

        // Aunque el contador del archivo esté desactualizado, nunca se reutiliza un Id existente.
        _ultimoConsecutivoPedido = maximoConsecutivo;
        ConservarOriginalSiHuboOmitidos(nombre, omitidos);
    }

    private void CargarVentas()
    {
        string nombre = NombreArchivoVentas;
        ArchivoVentasDto? archivo = LeerArchivoDeSede<ArchivoVentasDto>(nombre);
        if (archivo is null)
        {
            EscribirVentas();
            return;
        }

        VerificarSedeDeclarada(archivo.Sede, nombre);
        int omitidos = 0;
        int posicion = 0;
        foreach (VentaDto? dto in archivo.Ventas ?? Array.Empty<VentaDto?>())
        {
            posicion++;
            try
            {
                Venta venta = MapeadorDtos.AVenta(dto ?? throw new ArgumentException("Registro nulo."));
                string idPedido = venta.IdPedido;
                if (_ventas.Contiene(v => v.IdPedido == idPedido))
                {
                    throw new ArgumentException($"Ya hay una venta del pedido '{idPedido}'.");
                }
                _ventas.AgregarAlFinal(venta);
            }
            catch (ArgumentException ex)
            {
                omitidos++;
                Advertir($"{nombre}: la venta #{posicion} es inválida y se omitió ({ex.Message}).");
            }
        }
        ConservarOriginalSiHuboOmitidos(nombre, omitidos);
    }

    private void CargarInventarioGlobal()
    {
        string nombre = NombreArchivoInventarioGlobal;
        ArchivoInventarioGlobalDto? archivo = LeerArchivoDeSede<ArchivoInventarioGlobalDto>(nombre);
        if (archivo is null)
        {
            EscribirInventarioGlobal();
            return;
        }

        VerificarSedeDeclarada(archivo.Sede, nombre);
        int omitidos = 0;
        int posicion = 0;
        foreach (InventarioRemotoDto? dto in archivo.Inventarios ?? Array.Empty<InventarioRemotoDto?>())
        {
            posicion++;
            try
            {
                InventarioRemoto remoto = MapeadorDtos.AInventarioRemoto(dto ?? throw new ArgumentException("Registro nulo."));
                if (remoto.CodigoSede == CodigoSede)
                {
                    throw new ArgumentException("corresponde a la propia sede.");
                }
                if (!_inventariosRemotos.IntentarInsertar(remoto.CodigoSede, remoto))
                {
                    throw new ArgumentException($"La sede '{remoto.CodigoSede}' está repetida.");
                }
            }
            catch (ArgumentException ex)
            {
                omitidos++;
                Advertir($"{nombre}: el inventario remoto #{posicion} es inválido y se omitió ({ex.Message}).");
            }
        }
        ConservarOriginalSiHuboOmitidos(nombre, omitidos);
    }

    /// <summary>
    /// Lee un archivo de la sede. Devuelve null si hay que inicializarlo: no existe, está vacío o está corrupto
    /// (en los dos últimos casos se respalda y se registra una advertencia).
    /// </summary>
    private T? LeerArchivoDeSede<T>(string nombreArchivo) where T : class
    {
        string ruta = RutaArchivo(nombreArchivo);
        ResultadoLectura<T> lectura = ArchivoJson.Leer<T>(ruta);
        switch (lectura.Estado)
        {
            case EstadoLectura.Correcto:
                return lectura.Contenido;
            case EstadoLectura.NoExiste:
                return null;
            default:
                string? respaldo = ArchivoJson.MoverARespaldo(ruta, "corrupto");
                string destino = respaldo is null ? "no se pudo respaldar" : $"se respaldó como '{Path.GetFileName(respaldo)}'";
                Advertir($"{nombreArchivo}: {lectura.Detalle}; {destino} y se reinicializó.");
                return null;
        }
    }

    private void ConservarOriginalSiHuboOmitidos(string nombreArchivo, int omitidos)
    {
        if (omitidos == 0)
        {
            return;
        }
        string? copia = ArchivoJson.CopiarARespaldo(RutaArchivo(nombreArchivo), "omitidos");
        if (copia is not null)
        {
            Advertir($"{nombreArchivo}: se omitieron {omitidos} registro(s); el original se conservó en '{Path.GetFileName(copia)}'.");
        }
    }

    private void VerificarSedeDeclarada(string? sedeDeclarada, string nombreArchivo)
    {
        if (!string.IsNullOrWhiteSpace(sedeDeclarada) &&
            !string.Equals(sedeDeclarada.Trim(), CodigoSede, StringComparison.OrdinalIgnoreCase))
        {
            Advertir($"{nombreArchivo}: el archivo declara la sede '{sedeDeclarada}' pero pertenece a {CodigoSede}.");
        }
    }

    // =====================================================================
    // Escritura (siempre dentro del candado o durante la construcción)
    // =====================================================================

    private void EscribirInventario()
    {
        ItemInventario[] items = _inventario.ValoresInOrden();
        var dtos = new ItemInventarioDto[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            dtos[i] = MapeadorDtos.ADto(items[i]);
        }

        ReservaInventario[] reservas = _reservas.ValoresInOrden();
        var reservasDto = new ReservaDto[reservas.Length];
        for (int i = 0; i < reservas.Length; i++)
        {
            reservasDto[i] = MapeadorDtos.ADto(reservas[i]);
        }

        ArchivoJson.EscribirAtomico(RutaArchivo(NombreArchivoInventario), new ArchivoInventarioDto
        {
            Sede = CodigoSede,
            Items = dtos,
            Reservas = reservasDto,
            MensajesProcesados = _ordenMensajes.ToArray(),
        });
    }

    private void EscribirPedidos()
    {
        Pedido[] pedidos = _pedidos.ValoresInOrden();
        var dtos = new PedidoDto[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            dtos[i] = MapeadorDtos.ADto(pedidos[i]);
        }
        ArchivoJson.EscribirAtomico(RutaArchivo(NombreArchivoPedidos),
            new ArchivoPedidosDto { Sede = CodigoSede, UltimoConsecutivo = _ultimoConsecutivoPedido, Pedidos = dtos });
    }

    private void EscribirVentas()
    {
        Venta[] ventas = _ventas.ToArray();
        var dtos = new VentaDto[ventas.Length];
        for (int i = 0; i < ventas.Length; i++)
        {
            dtos[i] = MapeadorDtos.ADto(ventas[i]);
        }
        ArchivoJson.EscribirAtomico(RutaArchivo(NombreArchivoVentas),
            new ArchivoVentasDto { Sede = CodigoSede, Ventas = dtos });
    }

    private void EscribirInventarioGlobal()
    {
        InventarioRemoto[] remotos = _inventariosRemotos.ValoresInOrden();
        var dtos = new InventarioRemotoDto[remotos.Length];
        for (int i = 0; i < remotos.Length; i++)
        {
            dtos[i] = MapeadorDtos.ADto(remotos[i]);
        }
        ArchivoJson.EscribirAtomico(RutaArchivo(NombreArchivoInventarioGlobal),
            new ArchivoInventarioGlobalDto { Sede = CodigoSede, Inventarios = dtos });
    }

    // =====================================================================
    // Utilidades
    // =====================================================================

    private string RutaArchivo(string nombreArchivo) => Path.Combine(_directorioSede, nombreArchivo);

    private static string ClavePendiente(Pedido pedido) =>
        pedido.FechaCreacion.Ticks.ToString("D19", CultureInfo.InvariantCulture) + "|" + pedido.Id;

    /// <summary>
    /// Deja el índice de pendientes de acuerdo con el estado actual del pedido (lo agrega si está PendienteEntrega y lo
    /// saca si ya no lo está). Devuelve si estaba en el índice ANTES, para poder revertir si falla la escritura.
    /// </summary>
    private bool SincronizarPendiente(Pedido pedido)
    {
        string clave = ClavePendiente(pedido);
        bool estaba = _pendientes.ContieneClave(clave);
        bool debeEstar = pedido.Estado == EstadoPedido.PendienteEntrega;
        if (debeEstar && !estaba)
        {
            _pendientes.Insertar(clave, pedido);
        }
        else if (!debeEstar && estaba)
        {
            _pendientes.Eliminar(clave);
        }
        else if (debeEstar)
        {
            _pendientes.Actualizar(clave, pedido); // Misma clave, instancia posiblemente nueva.
        }
        return estaba;
    }

    /// <summary>Vuelve a dejar el pedido dentro o fuera del índice, como estaba antes de un intento de guardado fallido.</summary>
    private void RestaurarPendiente(Pedido pedido, bool estabaPendiente)
    {
        string clave = ClavePendiente(pedido);
        bool estaAhora = _pendientes.ContieneClave(clave);
        if (estabaPendiente && !estaAhora)
        {
            _pendientes.Insertar(clave, pedido);
        }
        else if (!estabaPendiente && estaAhora)
        {
            _pendientes.Eliminar(clave);
        }
    }

    private string FormatearIdPedido(int consecutivo) =>
        $"{CodigoSede}-{consecutivo.ToString("D4", CultureInfo.InvariantCulture)}";

    /// <summary>Devuelve el consecutivo si el Id tiene la forma "{SEDE}-NNNN" de esta sede; si no, 0.</summary>
    private int ExtraerConsecutivoPropio(string idPedido)
    {
        string prefijo = CodigoSede + "-";
        if (!idPedido.StartsWith(prefijo, StringComparison.Ordinal))
        {
            return 0;
        }
        return int.TryParse(idPedido.AsSpan(prefijo.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int numero)
            ? numero
            : 0;
    }

    private void Advertir(string mensaje) => _advertencias.AgregarAlFinal(mensaje);

    private static string NormalizarCodigo(string codigo, string nombreParametro)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            throw new ArgumentException("El código es obligatorio.", nombreParametro);
        }
        return codigo.Trim().ToUpperInvariant();
    }

    /// <summary>
    /// El código se usa como nombre de carpeta: solo se aceptan letras, dígitos, '-' y '_'
    /// (evita rutas como "../otra"). Tampoco puede coincidir con la carpeta de semilla.
    /// </summary>
    internal static string ValidarCodigoSede(string codigoSede)
    {
        string codigo = NormalizarCodigo(codigoSede, nameof(codigoSede));
        foreach (char caracter in codigo)
        {
            if (!char.IsLetterOrDigit(caracter) && caracter != '-' && caracter != '_')
            {
                throw new ArgumentException(
                    $"El código de sede '{codigoSede}' contiene el carácter inválido '{caracter}'. " +
                    "Use solo letras, dígitos, '-' o '_'.", nameof(codigoSede));
            }
        }
        if (string.Equals(codigo, NombreCarpetaSemilla, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{codigoSede}' está reservado para la carpeta de semilla.", nameof(codigoSede));
        }
        return codigo;
    }
}

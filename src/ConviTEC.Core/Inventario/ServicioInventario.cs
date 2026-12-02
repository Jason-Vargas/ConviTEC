using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Persistencia;
using ConviTEC.Core.Red;
using ConviTEC.Core.Reservas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Sedes;

namespace ConviTEC.Core.Inventario;

/// <summary>
/// Casos de uso de inventario de la sede:
/// <list type="bullet">
/// <item>Consultar el inventario local (recorrido in-orden del AVL: ordenado por código de producto).</item>
/// <item>Agregar unidades o registrar un producto en la sede. Se delega en <see cref="ParticipanteReservas"/>, el único
/// que modifica el inventario: comparte su cerrojo con las reservas, persiste y difunde ActualizacionInventario.</item>
/// <item>Catálogo global: cada producto conocido con su disponibilidad en cada sede (dato local exacto + copias
/// sincronizadas de las demás).</item>
/// </list>
/// </summary>
public sealed class ServicioInventario
{
    private readonly IRepositorioSede _repositorio;
    private readonly ParticipanteReservas _participante;
    private readonly GrafoDistribucion _grafo;

    public ServicioInventario(IRepositorioSede repositorio, ParticipanteReservas participante, GrafoDistribucion grafo)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _participante = participante ?? throw new ArgumentNullException(nameof(participante));
        _grafo = grafo ?? throw new ArgumentNullException(nameof(grafo));
    }

    public string CodigoSede => _repositorio.CodigoSede;

    /// <summary>Inventario local ordenado por código (recorrido in-orden del AVL).</summary>
    public ItemInventario[] ConsultarInventarioLocal() => _repositorio.ObtenerInventario();

    /// <summary>
    /// Agrega unidades a un producto. Si la sede no lo tenía pero existe en el catálogo global, lo registra con los
    /// datos del catálogo. Lanza <see cref="ElementoNoEncontradoException"/> si el código no existe en ningún lado
    /// (use <see cref="RegistrarProductoNuevoAsync"/>) y ArgumentOutOfRangeException si <paramref name="unidades"/> ≤ 0.
    /// </summary>
    public Task<ItemInventario> AgregarUnidadesAsync(string codigoProducto, int unidades, CancellationToken cancelacion = default)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            throw new ArgumentException("El código del producto es obligatorio.", nameof(codigoProducto));
        }
        if (unidades <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unidades), unidades, "Las unidades a agregar deben ser mayores que cero.");
        }

        if (_repositorio.IntentarObtenerItem(codigoProducto, out _))
        {
            return _participante.AgregarExistenciasAsync(codigoProducto, unidades, cancelacion);
        }
        if (IntentarObtenerDisponibilidad(codigoProducto, out DisponibilidadProducto? delCatalogo))
        {
            return _participante.RegistrarProductoAsync(delCatalogo.Producto, unidades, cancelacion);
        }
        throw new ElementoNoEncontradoException(
            $"El producto '{codigoProducto.Trim()}' no existe en el catálogo. Regístrelo como producto nuevo.");
    }

    /// <summary>
    /// Registra un producto que no existe en ninguna sede conocida. Lanza <see cref="ClaveDuplicadaException"/> si el
    /// código ya existe en el catálogo global (en ese caso use <see cref="AgregarUnidadesAsync"/>).
    /// </summary>
    public Task<ItemInventario> RegistrarProductoNuevoAsync(Producto producto, int cantidadInicial, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(producto);
        if (cantidadInicial < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidadInicial), cantidadInicial, "La cantidad inicial no puede ser negativa.");
        }
        if (IntentarObtenerDisponibilidad(producto.Codigo, out _))
        {
            throw new ClaveDuplicadaException(producto.Codigo);
        }
        return _participante.RegistrarProductoAsync(producto, cantidadInicial, cancelacion);
    }

    /// <summary>
    /// Catálogo global ordenado por código: todo producto que tenga la sede local o alguna copia remota, con una
    /// entrada por cada sede de la red. Si un producto aparece con datos distintos, se toman los de la sede local
    /// y, si no lo tiene, los de la primera sede (por código) que lo reporta.
    /// </summary>
    public DisponibilidadProducto[] ObtenerCatalogoGlobal()
    {
        Sede[] sedes = _grafo.ObtenerSedes();

        // Producto → (datos del producto, disponible por sede). Todo con AVL propios.
        var productos = new ArbolAVL<string, Producto>();
        var disponiblePorProducto = new ArbolAVL<string, ArbolAVL<string, int>>();

        foreach (ItemInventario item in _repositorio.ObtenerInventario())
        {
            Registrar(productos, disponiblePorProducto, item.Producto, CodigoSede, item.Disponible);
        }

        var remotos = new ArbolAVL<string, InventarioRemoto>();
        foreach (Sede sede in sedes)
        {
            if (sede.Codigo != CodigoSede && _repositorio.IntentarObtenerInventarioRemoto(sede.Codigo, out InventarioRemoto? remoto))
            {
                remotos.Insertar(sede.Codigo, remoto);
                foreach (ExistenciaRemota existencia in remoto.ObtenerExistencias())
                {
                    Registrar(productos, disponiblePorProducto, existencia.Producto, sede.Codigo, existencia.CantidadDisponible);
                }
            }
        }

        ParClaveValor<string, Producto>[] ordenados = productos.RecorridoInOrden();
        var catalogo = new DisponibilidadProducto[ordenados.Length];
        for (int p = 0; p < ordenados.Length; p++)
        {
            ArbolAVL<string, int> porSede = disponiblePorProducto.Buscar(ordenados[p].Clave);
            var detalle = new DisponibilidadSede[sedes.Length];
            for (int s = 0; s < sedes.Length; s++)
            {
                bool esLocal = sedes[s].Codigo == CodigoSede;
                bool tieneDatos = esLocal || remotos.ContieneClave(sedes[s].Codigo);
                DateTime? fecha = !esLocal && remotos.IntentarBuscar(sedes[s].Codigo, out InventarioRemoto? remoto)
                    ? remoto.FechaActualizacion
                    : null;
                int disponible = porSede.IntentarBuscar(sedes[s].Codigo, out int cantidad) ? cantidad : 0;
                detalle[s] = new DisponibilidadSede(sedes[s].Codigo, sedes[s].Nombre, disponible, esLocal, tieneDatos, fecha);
            }
            catalogo[p] = new DisponibilidadProducto(ordenados[p].Valor, detalle);
        }
        return catalogo;
    }

    /// <summary>Disponibilidad global de un producto; false si no está en el catálogo global.</summary>
    public bool IntentarObtenerDisponibilidad(string codigoProducto, [MaybeNullWhen(false)] out DisponibilidadProducto disponibilidad)
    {
        disponibilidad = null;
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            return false;
        }

        string codigo = codigoProducto.Trim().ToUpperInvariant();
        foreach (DisponibilidadProducto producto in ObtenerCatalogoGlobal())
        {
            if (producto.Producto.Codigo == codigo)
            {
                disponibilidad = producto;
                return true;
            }
        }
        return false;
    }

    private static void Registrar(ArbolAVL<string, Producto> productos, ArbolAVL<string, ArbolAVL<string, int>> disponibles,
        Producto producto, string sede, int disponible)
    {
        productos.IntentarInsertar(producto.Codigo, producto); // Conserva los primeros datos (los locales van primero).
        if (!disponibles.IntentarBuscar(producto.Codigo, out ArbolAVL<string, int>? porSede))
        {
            porSede = new ArbolAVL<string, int>();
            disponibles.Insertar(producto.Codigo, porSede);
        }
        porSede.InsertarOActualizar(sede, disponible);
    }
}

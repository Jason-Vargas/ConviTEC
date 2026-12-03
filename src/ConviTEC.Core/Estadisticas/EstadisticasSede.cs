using System;
using ConviTEC.Core.Mensajeria;
using ConviTEC.Core.Mensajeria.Cargas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;

namespace ConviTEC.Core.Estadisticas;

/// <summary>
/// Instantánea inmutable de las estadísticas de UNA sede en un momento dado: ingresos por producto y pedidos entregados.
/// La propia sede la arma desde sus datos locales; las demás sedes la reciben por mensaje y la guardan como copia remota.
/// Sin productos repetidos ni pedidos repetidos (invariante).
/// </summary>
public sealed class EstadisticasSede
{
    private readonly IngresoProducto[] _ingresos;
    private readonly PedidoEntregadoSede[] _pedidos;

    /// <exception cref="ArgumentException">Si hay datos nulos, negativos o repetidos.</exception>
    public EstadisticasSede(string codigoSede, DateTime fechaActualizacion, IngresoProducto[] ingresos, PedidoEntregadoSede[] pedidosEntregados)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }
        ArgumentNullException.ThrowIfNull(ingresos);
        ArgumentNullException.ThrowIfNull(pedidosEntregados);

        var codigos = new ArbolAVL<string, bool>();
        foreach (IngresoProducto ingreso in ingresos)
        {
            if (ingreso is null)
            {
                throw new ArgumentException("Hay un ingreso nulo.", nameof(ingresos));
            }
            if (ingreso.UnidadesVendidas < 0 || ingreso.Ingresos < 0)
            {
                throw new ArgumentException($"El producto {ingreso.CodigoProducto} tiene valores negativos.", nameof(ingresos));
            }
            if (!codigos.IntentarInsertar(ingreso.CodigoProducto, true))
            {
                throw new ArgumentException($"El producto {ingreso.CodigoProducto} está repetido.", nameof(ingresos));
            }
        }

        var ids = new ArbolAVL<string, bool>();
        foreach (PedidoEntregadoSede pedido in pedidosEntregados)
        {
            if (pedido is null)
            {
                throw new ArgumentException("Hay un pedido nulo.", nameof(pedidosEntregados));
            }
            if (!ids.IntentarInsertar(pedido.IdPedido, true))
            {
                throw new ArgumentException($"El pedido {pedido.IdPedido} está repetido.", nameof(pedidosEntregados));
            }
        }

        CodigoSede = codigoSede.Trim().ToUpperInvariant();
        FechaActualizacion = fechaActualizacion;
        _ingresos = (IngresoProducto[])ingresos.Clone();
        _pedidos = (PedidoEntregadoSede[])pedidosEntregados.Clone();
    }

    public string CodigoSede { get; }

    /// <summary>Momento (UTC, reloj de la sede de origen) en que se generó la instantánea.</summary>
    public DateTime FechaActualizacion { get; }

    public IngresoProducto[] ObtenerIngresos() => (IngresoProducto[])_ingresos.Clone();

    public PedidoEntregadoSede[] ObtenerPedidosEntregados() => (PedidoEntregadoSede[])_pedidos.Clone();

    /// <summary>Convierte la instantánea en la carga del mensaje <see cref="TipoMensaje.ActualizacionEstadisticas"/>.</summary>
    public ActualizacionEstadisticasCarga ACarga()
    {
        var ingresos = new IngresoProductoPublicadoCarga?[_ingresos.Length];
        for (int i = 0; i < _ingresos.Length; i++)
        {
            ingresos[i] = new IngresoProductoPublicadoCarga
            {
                CodigoProducto = _ingresos[i].CodigoProducto,
                NombreProducto = _ingresos[i].NombreProducto,
                UnidadesVendidas = _ingresos[i].UnidadesVendidas,
                Ingresos = _ingresos[i].Ingresos,
            };
        }

        var pedidos = new PedidoEntregadoPublicadoCarga?[_pedidos.Length];
        for (int i = 0; i < _pedidos.Length; i++)
        {
            pedidos[i] = new PedidoEntregadoPublicadoCarga
            {
                IdPedido = _pedidos[i].IdPedido,
                Destino = _pedidos[i].Destino,
                FechaCreacion = _pedidos[i].FechaCreacion,
                FechaEntrega = _pedidos[i].FechaEntrega,
                Monto = _pedidos[i].Monto,
                TiempoTrasladoMinutos = _pedidos[i].TiempoTrasladoMinutos,
            };
        }
        return new ActualizacionEstadisticasCarga { IngresosPorProducto = ingresos, PedidosEntregados = pedidos };
    }

    /// <summary>
    /// Construye la instantánea desde datos que vienen de otra sede (mensaje o archivo). Nunca lanza por registros malos:
    /// los inválidos (nulos, sin código, negativos) o repetidos se omiten y se informan con <paramref name="advertir"/>.
    /// </summary>
    public static EstadisticasSede Desde(string codigoSede, DateTime fechaActualizacion, ActualizacionEstadisticasCarga carga,
        Action<string> advertir)
    {
        ArgumentNullException.ThrowIfNull(carga);
        ArgumentNullException.ThrowIfNull(advertir);

        var ingresos = new ListaEnlazada<IngresoProducto>();
        var codigos = new ArbolAVL<string, bool>();
        foreach (IngresoProductoPublicadoCarga? publicado in carga.IngresosPorProducto ?? Array.Empty<IngresoProductoPublicadoCarga?>())
        {
            try
            {
                if (publicado is null || string.IsNullOrWhiteSpace(publicado.CodigoProducto))
                {
                    throw new ArgumentException("ingreso sin código de producto");
                }
                string codigo = publicado.CodigoProducto.Trim().ToUpperInvariant();
                if (publicado.UnidadesVendidas < 0 || publicado.Ingresos < 0)
                {
                    throw new ArgumentException($"producto {codigo} con valores negativos");
                }
                if (!codigos.IntentarInsertar(codigo, true))
                {
                    throw new ArgumentException($"producto {codigo} repetido");
                }
                ingresos.AgregarAlFinal(new IngresoProducto(codigo,
                    string.IsNullOrWhiteSpace(publicado.NombreProducto) ? codigo : publicado.NombreProducto.Trim(),
                    publicado.UnidadesVendidas, publicado.Ingresos));
            }
            catch (ArgumentException ex)
            {
                advertir($"Ingreso inválido en las estadísticas de {codigoSede}: {ex.Message}.");
            }
        }

        var pedidos = new ListaEnlazada<PedidoEntregadoSede>();
        var ids = new ArbolAVL<string, bool>();
        foreach (PedidoEntregadoPublicadoCarga? publicado in carga.PedidosEntregados ?? Array.Empty<PedidoEntregadoPublicadoCarga?>())
        {
            try
            {
                if (publicado is null)
                {
                    throw new ArgumentException("pedido nulo");
                }
                var pedido = new PedidoEntregadoSede(publicado.IdPedido ?? string.Empty, publicado.Destino ?? string.Empty,
                    publicado.FechaCreacion, publicado.FechaEntrega, publicado.Monto, publicado.TiempoTrasladoMinutos);
                if (!ids.IntentarInsertar(pedido.IdPedido, true))
                {
                    throw new ArgumentException($"pedido {pedido.IdPedido} repetido");
                }
                pedidos.AgregarAlFinal(pedido);
            }
            catch (ArgumentException ex)
            {
                advertir($"Pedido inválido en las estadísticas de {codigoSede}: {ex.Message}.");
            }
        }

        return new EstadisticasSede(codigoSede, fechaActualizacion, ingresos.ToArray(), pedidos.ToArray());
    }
}

using System;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Inventarios;

/// <summary>
/// Existencias de un producto en la sede local.
/// <para>Invariante: 0 ≤ CantidadReservada ≤ Cantidad. Disponible = Cantidad - CantidadReservada.</para>
/// Una cantidad en 0 es válida (producto agotado pero registrado en la sede).
/// <para>
/// Ciclo de una reserva (protocolo de dos fases): <see cref="Reservar"/> aparta unidades mientras se reúne
/// todo el pedido; <see cref="LiberarReserva"/> las devuelve si el pedido falla;
/// <see cref="ConfirmarSalida"/> las descuenta definitivamente cuando el pedido se ACEPTA (pasa a PendienteEntrega).
/// </para>
/// </summary>
public sealed class ItemInventario
{
    public ItemInventario(Producto producto, int cantidad, int cantidadReservada = 0)
    {
        Producto = Validacion.NoNulo(producto, nameof(producto), "Producto del inventario");
        Cantidad = Validacion.EnteroNoNegativo(cantidad, nameof(cantidad), "Cantidad en inventario");
        CantidadReservada = Validacion.EnteroNoNegativo(cantidadReservada, nameof(cantidadReservada), "Cantidad reservada");
        if (cantidadReservada > cantidad)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidadReservada), cantidadReservada,
                $"La cantidad reservada ({cantidadReservada}) no puede superar la cantidad en inventario ({cantidad}).");
        }
    }

    public Producto Producto { get; }

    public string CodigoProducto => Producto.Codigo;

    /// <summary>Unidades físicas en la sede (incluye las reservadas).</summary>
    public int Cantidad { get; private set; }

    /// <summary>Unidades apartadas para pedidos que aún no se entregan.</summary>
    public int CantidadReservada { get; private set; }

    /// <summary>Unidades que se pueden reservar o vender.</summary>
    public int Disponible => Cantidad - CantidadReservada;

    /// <summary>Suma unidades al inventario (reabastecimiento).</summary>
    public void AgregarExistencias(int unidades)
    {
        Validacion.EnteroPositivo(unidades, nameof(unidades), "Unidades a agregar");
        Cantidad += unidades;
    }

    /// <summary>Aparta unidades para un pedido. Lanza <see cref="StockInsuficienteException"/> si no alcanzan.</summary>
    public void Reservar(int unidades)
    {
        Validacion.EnteroPositivo(unidades, nameof(unidades), "Unidades a reservar");
        if (unidades > Disponible)
        {
            throw new StockInsuficienteException(CodigoProducto, unidades, Disponible);
        }
        CantidadReservada += unidades;
    }

    /// <summary>Devuelve a disponible unidades reservadas (p. ej. pedido cancelado).</summary>
    public void LiberarReserva(int unidades)
    {
        Validacion.EnteroPositivo(unidades, nameof(unidades), "Unidades a liberar");
        if (unidades > CantidadReservada)
        {
            throw new InvalidOperationException(
                $"No se pueden liberar {unidades} unidades de '{CodigoProducto}': solo hay {CantidadReservada} reservadas.");
        }
        CantidadReservada -= unidades;
    }

    /// <summary>Descuenta definitivamente unidades previamente reservadas (pedido aceptado y confirmado).</summary>
    public void ConfirmarSalida(int unidades)
    {
        Validacion.EnteroPositivo(unidades, nameof(unidades), "Unidades a despachar");
        if (unidades > CantidadReservada)
        {
            throw new InvalidOperationException(
                $"No se pueden despachar {unidades} unidades de '{CodigoProducto}': solo hay {CantidadReservada} reservadas.");
        }
        CantidadReservada -= unidades;
        Cantidad -= unidades;
    }

    public override string ToString() => $"{CodigoProducto}: {Cantidad} (reservadas {CantidadReservada})";
}

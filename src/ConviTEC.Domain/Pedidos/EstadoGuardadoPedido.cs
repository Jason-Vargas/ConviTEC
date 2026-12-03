using System;

namespace ConviTEC.Domain.Pedidos;

/// <summary>
/// Foto de los datos de un <see cref="Pedido"/> que cambian con sus transiciones (estado, motivo, tiempo de traslado y
/// fecha de entrega). Sirve para revertir en memoria un cambio que no se pudo guardar en disco
/// (<see cref="Pedido.CapturarEstado"/> y <see cref="Pedido.RestaurarEstado"/>).
/// </summary>
public readonly record struct EstadoGuardadoPedido(
    EstadoPedido Estado,
    string? MotivoRechazo,
    double? TiempoTrasladoMinutos,
    DateTime? FechaEntrega);

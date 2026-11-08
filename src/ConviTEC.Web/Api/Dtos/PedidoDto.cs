using System;
using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Pedido con su detalle.</summary>
public sealed record PedidoDto(string Id, DateTime FechaCreacion, EstadoPedido Estado, string SedeReceptora, string Destino, decimal Monto, string[] SedesParticipantes, LineaPedidoDto[] Lineas, string? MotivoRechazo, double? TiempoTrasladoMinutos, DateTime? FechaEntrega);

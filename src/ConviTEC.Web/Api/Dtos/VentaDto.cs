using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Venta generada al entregar un pedido.</summary>
public sealed record VentaDto(string IdPedido, string CodigoSede, DateTime Fecha, decimal Monto, int CantidadArticulos, LineaVentaDto[] Lineas);

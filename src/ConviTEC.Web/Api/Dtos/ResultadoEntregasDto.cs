using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Resultado de ejecutar entregas (una parada o el recorrido completo).</summary>
public sealed record ResultadoEntregasDto(bool HuboEntregas, string Mensaje, string UbicacionInicial, string UbicacionFinal, int TiempoTotalMinutos, ParadaDto[] Paradas, VentaDto[] Ventas, NoEntregableDto[] NoEntregables, DateTime Salida);

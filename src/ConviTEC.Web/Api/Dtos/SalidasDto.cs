using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Salidas diarias de la sede: las horas configuradas, la próxima y las siguientes para elegir.</summary>
public sealed record SalidasDto(string[] Horas, DateTime Proxima, DateTime[] Disponibles);

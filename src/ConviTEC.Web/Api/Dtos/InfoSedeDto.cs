namespace ConviTEC.Web.Api.Dtos;

/// <summary>Información de la instancia (GET /api/sede).</summary>
public sealed record InfoSedeDto(string Codigo, string Nombre, string Nodo, bool RabbitMqConectado, string ServidorRabbitMq, EstadoSedeDto[] Sedes, string[] AdvertenciasCarga, string? Ubicacion = null, double? Latitud = null, double? Longitud = null, bool OtraInstanciaConectada = false);

using System;

namespace ConviTEC.Web.Api.Dtos;

/// <summary>Disponibilidad de un producto en una sede (TieneDatos = false si no se ha recibido su inventario).</summary>
public sealed record DisponibilidadSedeDto(string CodigoSede, string NombreSede, int Disponible, bool EsLocal, bool TieneDatos, DateTime? Actualizado);

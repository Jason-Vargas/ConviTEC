using System;

namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>
/// Inventario disponible COMPLETO de la sede que publica (instantánea, no un delta): quien la recibe reemplaza
/// su copia de esa sede. Así una actualización perdida se corrige sola con la siguiente.
/// </summary>
public sealed class ActualizacionInventarioCarga : CargaMensaje
{
    public ExistenciaPublicadaCarga?[] Existencias { get; set; } = Array.Empty<ExistenciaPublicadaCarga?>();

    public override TipoMensaje ObtenerTipo() => TipoMensaje.ActualizacionInventario;
}

namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>Al arrancar: "envíenme su inventario". No lleva datos; quien la recibe responde con su instantánea.</summary>
public sealed class SolicitudSincronizacionCarga : CargaMensaje
{
    public override TipoMensaje ObtenerTipo() => TipoMensaje.SolicitudSincronizacion;
}

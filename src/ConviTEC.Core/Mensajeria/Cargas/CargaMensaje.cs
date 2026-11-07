namespace ConviTEC.Core.Mensajeria.Cargas;

/// <summary>
/// Contenido (payload) de un mensaje. Cada tipo de mensaje tiene su clase de carga.
/// Son contratos de datos simples (propiedades públicas y arreglos T[]) para poder serializarlos a JSON;
/// la validación semántica la hace quien los procesa, porque vienen de otra sede.
/// </summary>
public abstract class CargaMensaje
{
    /// <summary>Tipo de mensaje al que corresponde esta carga (método, no propiedad, para no serializarlo).</summary>
    public abstract TipoMensaje ObtenerTipo();
}

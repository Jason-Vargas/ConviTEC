namespace ConviTEC.Core.Estadisticas;

/// <summary>Cuánto aportó una sede a los ingresos globales de un producto. Inmutable.</summary>
public sealed class AporteSede
{
    public AporteSede(string codigoSede, int unidadesVendidas, decimal ingresos)
    {
        CodigoSede = codigoSede;
        UnidadesVendidas = unidadesVendidas;
        Ingresos = ingresos;
    }

    public string CodigoSede { get; }

    public int UnidadesVendidas { get; }

    public decimal Ingresos { get; }
}

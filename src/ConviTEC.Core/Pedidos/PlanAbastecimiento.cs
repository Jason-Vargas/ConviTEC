using ConviTEC.Core.Reservas;
using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Core.Pedidos;

/// <summary>Resultado de <see cref="PlanificadorAbastecimiento"/>: qué sede aporta qué, o por qué no alcanza.</summary>
public sealed class PlanAbastecimiento
{
    private readonly LineaPedido[] _lineas;
    private readonly AsignacionReserva[] _asignaciones;
    private readonly string[] _sedes;

    internal PlanAbastecimiento(bool suficiente, string? motivo, LineaPedido[] lineas, AsignacionReserva[] asignaciones, string[] sedes)
    {
        Suficiente = suficiente;
        Motivo = motivo;
        _lineas = lineas;
        _asignaciones = asignaciones;
        _sedes = sedes;
    }

    /// <summary>true si entre la sede local y las sedes alcanzables hay disponibilidad para todo el pedido.</summary>
    public bool Suficiente { get; }

    /// <summary>Qué faltó (null si es suficiente).</summary>
    public string? Motivo { get; }

    /// <summary>Líneas del pedido (un producto puede aparecer partido en varias sedes).</summary>
    public LineaPedido[] ObtenerLineas() => Copiar(_lineas);

    /// <summary>Una asignación por sede participante, lista para el <see cref="CoordinadorReservas"/>.</summary>
    public AsignacionReserva[] ObtenerAsignaciones() => Copiar(_asignaciones);

    /// <summary>Códigos de las sedes participantes.</summary>
    public string[] ObtenerSedes() => Copiar(_sedes);

    private static T[] Copiar<T>(T[] origen)
    {
        var copia = new T[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = origen[i];
        }
        return copia;
    }
}

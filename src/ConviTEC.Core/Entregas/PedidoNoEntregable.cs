using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Core.Entregas;

/// <summary>Por qué un pedido pendiente no puede incluirse en el recorrido.</summary>
public enum MotivoNoEntregable
{
    /// <summary>El destino del pedido no es un vértice de la red.</summary>
    DestinoDesconocido,

    /// <summary>El destino existe pero no hay camino desde la ubicación de salida.</summary>
    DestinoInalcanzable,
}

/// <summary>Pedido que quedó fuera del recorrido, con el motivo explícito.</summary>
public sealed class PedidoNoEntregable
{
    internal PedidoNoEntregable(Pedido pedido, MotivoNoEntregable motivo, string detalle)
    {
        Pedido = pedido;
        Motivo = motivo;
        Detalle = detalle;
    }

    public Pedido Pedido { get; }

    public MotivoNoEntregable Motivo { get; }

    /// <summary>Explicación legible (para mostrar en la interfaz o registrar como motivo de rechazo).</summary>
    public string Detalle { get; }

    public override string ToString() => $"{Pedido.Id}: {Detalle}";
}

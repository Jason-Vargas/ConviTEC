namespace ConviTEC.Core.Mensajeria;

/// <summary>Tipos de mensaje que intercambian las sedes por RabbitMQ.</summary>
public enum TipoMensaje
{
    /// <summary>Coordinadora → dueña: "apártame estas unidades para el pedido X" (fase 1). Espera respuesta.</summary>
    SolicitudReserva,

    /// <summary>Dueña → coordinadora: aceptada o rechazada, con las cantidades por producto.</summary>
    RespuestaReserva,

    /// <summary>Coordinadora → dueña: descontar definitivamente lo reservado (fase 2, éxito).</summary>
    ConfirmarReserva,

    /// <summary>Coordinadora → dueña: devolver lo reservado a disponible (fase 2, aborto).</summary>
    LiberarReserva,

    /// <summary>Dueña → todas (difusión) o → una (respuesta a sincronización): su stock disponible.</summary>
    ActualizacionInventario,

    /// <summary>Al arrancar, una sede pide a todas su inventario.</summary>
    SolicitudSincronizacion,

    /// <summary>Sede → todas (difusión) o → una (respuesta a sincronización): sus ingresos por producto y pedidos entregados.</summary>
    ActualizacionEstadisticas,
}

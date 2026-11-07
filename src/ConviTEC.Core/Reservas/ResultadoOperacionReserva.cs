namespace ConviTEC.Core.Reservas;

/// <summary>Resultado de aplicar ConfirmarReserva o LiberarReserva en la sede dueña.</summary>
public enum ResultadoOperacionReserva
{
    /// <summary>Se aplicó el cambio (inventario y reserva actualizados).</summary>
    Aplicada,

    /// <summary>
    /// No se hizo nada porque ya estaba aplicado: mismo IdMensaje repetido, o la reserva ya estaba en el estado
    /// destino. Es el comportamiento idempotente esperado ante reentregas.
    /// </summary>
    YaAplicada,

    /// <summary>
    /// No existía reserva del pedido. Al liberar se deja una "lápida" para rechazar una solicitud tardía;
    /// al confirmar es una inconsistencia que se registra en el log.
    /// </summary>
    ReservaInexistente,

    /// <summary>El estado de la reserva no permite la operación (p. ej. liberar algo ya confirmado).</summary>
    EstadoIncompatible,
}

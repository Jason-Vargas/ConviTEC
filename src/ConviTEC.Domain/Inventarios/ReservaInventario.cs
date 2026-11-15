using System;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Inventarios;

/// <summary>Estados de una reserva en la sede dueña del inventario (protocolo de dos fases).</summary>
public enum EstadoReserva
{
    /// <summary>Fase 1: las unidades están apartadas (CantidadReservada).</summary>
    Reservada,

    /// <summary>Fase 2 exitosa: las unidades se descontaron definitivamente.</summary>
    Confirmada,

    /// <summary>Fase 2 abortada: las unidades se devolvieron a disponible.</summary>
    Liberada,
}

/// <summary>
/// Registro, en la sede DUEÑA del inventario, de las unidades que apartó para un pedido de otra sede (o de sí misma).
/// Se identifica por el Id del pedido: una sede tiene a lo sumo una reserva por pedido.
/// <para>
/// INMUTABLE: <see cref="Confirmar"/> y <see cref="Liberar"/> devuelven una instancia nueva. Así el repositorio puede
/// revertir al valor anterior si la escritura en disco falla.
/// </para>
/// <para>
/// Una reserva Liberada SIN líneas es una "lápida": se recibió la orden de liberar antes (o en lugar) de la
/// solicitud. Si después llega la solicitud de ese pedido, se rechaza, porque el coordinador ya la abortó.
/// </para>
/// </summary>
public sealed class ReservaInventario
{
    private readonly LineaReserva[] _lineas;

    /// <summary>Crea una reserva nueva en estado Reservada. Exige al menos una línea y productos no repetidos.</summary>
    public ReservaInventario(string idPedido, string sedeCoordinadora, LineaReserva[] lineas, DateTime fechaCreacion)
        : this(idPedido, sedeCoordinadora, ValidarLineas(lineas), EstadoReserva.Reservada, fechaCreacion, fechaCreacion, null)
    {
    }

    private ReservaInventario(string idPedido, string sedeCoordinadora, LineaReserva[] lineas, EstadoReserva estado,
        DateTime fechaCreacion, DateTime fechaActualizacion, string? motivo)
    {
        IdPedido = Validacion.Codigo(idPedido, nameof(idPedido), "Pedido de la reserva");
        SedeCoordinadora = Validacion.Codigo(sedeCoordinadora, nameof(sedeCoordinadora), "Sede coordinadora de la reserva");
        _lineas = lineas;
        Estado = estado;
        FechaCreacion = fechaCreacion;
        FechaActualizacion = fechaActualizacion;
        Motivo = motivo;
    }

    public string IdPedido { get; }

    /// <summary>Sede que recibió el pedido y coordina las reservas.</summary>
    public string SedeCoordinadora { get; }

    public EstadoReserva Estado { get; }

    public DateTime FechaCreacion { get; }

    public DateTime FechaActualizacion { get; }

    /// <summary>Motivo de la liberación (si aplica).</summary>
    public string? Motivo { get; }

    public int CantidadLineas => _lineas.Length;

    /// <summary>Indica si es una liberación recibida sin reserva previa (lápida).</summary>
    public bool EsLapida => Estado == EstadoReserva.Liberada && _lineas.Length == 0;

    /// <summary>Copia de las líneas reservadas.</summary>
    public LineaReserva[] ObtenerLineas()
    {
        var copia = new LineaReserva[_lineas.Length];
        for (int i = 0; i < _lineas.Length; i++)
        {
            copia[i] = _lineas[i];
        }
        return copia;
    }

    /// <summary>Reservada → Confirmada (nueva instancia).</summary>
    public ReservaInventario Confirmar(DateTime fecha)
    {
        ExigirReservada("confirmar");
        return new ReservaInventario(IdPedido, SedeCoordinadora, _lineas, EstadoReserva.Confirmada, FechaCreacion, fecha, null);
    }

    /// <summary>Reservada → Liberada (nueva instancia).</summary>
    public ReservaInventario Liberar(DateTime fecha, string? motivo)
    {
        ExigirReservada("liberar");
        return new ReservaInventario(IdPedido, SedeCoordinadora, _lineas, EstadoReserva.Liberada, FechaCreacion, fecha,
            Validacion.TextoOpcional(motivo));
    }

    /// <summary>Lápida: liberación de un pedido del que no había reserva.</summary>
    public static ReservaInventario CrearLapida(string idPedido, string sedeCoordinadora, DateTime fecha, string? motivo) =>
        new(idPedido, sedeCoordinadora, Array.Empty<LineaReserva>(), EstadoReserva.Liberada, fecha, fecha,
            Validacion.TextoOpcional(motivo));

    /// <summary>
    /// Reconstruye una reserva guardada (persistencia). Valida la coherencia: solo una lápida puede no tener líneas.
    /// </summary>
    public static ReservaInventario Restaurar(string idPedido, string sedeCoordinadora, LineaReserva[] lineas,
        EstadoReserva estado, DateTime fechaCreacion, DateTime fechaActualizacion, string? motivo)
    {
        Validacion.NoNulo(lineas, nameof(lineas), "Líneas de la reserva");
        if (!Enum.IsDefined(estado))
        {
            throw new ArgumentOutOfRangeException(nameof(estado), estado, "Estado de reserva desconocido.");
        }
        LineaReserva[] validadas = lineas.Length == 0 && estado == EstadoReserva.Liberada ? lineas : ValidarLineas(lineas);
        return new ReservaInventario(idPedido, sedeCoordinadora, validadas, estado, fechaCreacion, fechaActualizacion,
            Validacion.TextoOpcional(motivo));
    }

    public override string ToString() => $"Reserva {IdPedido} ({Estado}, {_lineas.Length} línea(s))";

    private void ExigirReservada(string operacion)
    {
        if (Estado != EstadoReserva.Reservada)
        {
            throw new InvalidOperationException($"No se puede {operacion} la reserva del pedido '{IdPedido}' porque está {Estado}.");
        }
    }

    private static LineaReserva[] ValidarLineas(LineaReserva[] lineas)
    {
        Validacion.NoNulo(lineas, nameof(lineas), "Líneas de la reserva");
        if (lineas.Length == 0)
        {
            throw new ArgumentException("Una reserva debe tener al menos una línea.", nameof(lineas));
        }

        var copia = new LineaReserva[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            copia[i] = lineas[i] ?? throw new ArgumentException($"La línea {i} de la reserva es nula.", nameof(lineas));
            for (int j = 0; j < i; j++)
            {
                if (copia[j].CodigoProducto == copia[i].CodigoProducto)
                {
                    throw new ArgumentException($"El producto '{copia[i].CodigoProducto}' está repetido en la reserva.", nameof(lineas));
                }
            }
        }
        return copia;
    }
}

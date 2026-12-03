using System;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Pedidos;

/// <summary>
/// Pedido recibido por una sede (<see cref="SedeReceptora"/>) para entregar en <see cref="DestinoEntrega"/>.
/// Puede abastecerse desde varias sedes; cada <see cref="LineaPedido"/> indica qué sede aporta qué.
/// <para>
/// El estado solo cambia mediante <see cref="Confirmar"/>, <see cref="Cancelar"/> y <see cref="MarcarEntregado"/>,
/// que validan la transición (ver <see cref="EstadoPedido"/>). Las líneas solo se modifican en estado Reservando.
/// </para>
/// </summary>
public sealed class Pedido
{
    private readonly ListaEnlazada<LineaPedido> _detalle = new();

    /// <summary>Crea un pedido nuevo en estado <see cref="EstadoPedido.Reservando"/> y sin líneas.</summary>
    public Pedido(string id, DateTime fechaCreacion, string sedeReceptora, string destinoEntrega)
    {
        Id = Validacion.Codigo(id, nameof(id), "Id del pedido");
        FechaCreacion = fechaCreacion;
        SedeReceptora = Validacion.Codigo(sedeReceptora, nameof(sedeReceptora), "Sede receptora del pedido");
        DestinoEntrega = Validacion.TextoRequerido(destinoEntrega, nameof(destinoEntrega), "Destino de entrega del pedido");
        Estado = EstadoPedido.Reservando;
    }

    /// <summary>Identificador único, formado por el código de la sede receptora y un consecutivo (p. ej. "SJO-0001").</summary>
    public string Id { get; }

    public DateTime FechaCreacion { get; }

    public EstadoPedido Estado { get; private set; }

    /// <summary>Código de la sede donde se registró el pedido.</summary>
    public string SedeReceptora { get; }

    /// <summary>Nodo del grafo donde se debe entregar.</summary>
    public string DestinoEntrega { get; }

    /// <summary>Motivo de cancelación o rechazo; null si el pedido no fue cancelado.</summary>
    public string? MotivoRechazo { get; private set; }

    /// <summary>Minutos que tomó el traslado; se llena al entregar.</summary>
    public double? TiempoTrasladoMinutos { get; private set; }

    /// <summary>Momento de la entrega; se llena al entregar.</summary>
    public DateTime? FechaEntrega { get; private set; }

    public int CantidadLineas => _detalle.Conteo;

    /// <summary>Suma de los subtotales de todas las líneas.</summary>
    public decimal MontoTotal
    {
        get
        {
            decimal total = 0;
            foreach (LineaPedido linea in _detalle)
            {
                total += linea.Subtotal;
            }
            return total;
        }
    }

    /// <summary>Copia de las líneas del pedido, en el orden en que se agregaron.</summary>
    public LineaPedido[] ObtenerDetalle() => _detalle.ToArray();

    /// <summary>
    /// Códigos de las sedes que aportan al menos una línea, sin repetir y en orden de aparición.
    /// Se calcula a partir del detalle para que nunca quede desincronizado.
    /// </summary>
    public string[] ObtenerSedesParticipantes()
    {
        var sedes = new ListaEnlazada<string>();
        foreach (LineaPedido linea in _detalle)
        {
            string sede = linea.SedeOrigen;
            if (!sedes.Contiene(s => s == sede))
            {
                sedes.AgregarAlFinal(sede);
            }
        }
        return sedes.ToArray();
    }

    /// <summary>Total de unidades pedidas de un producto, sumando todas las sedes que lo aportan.</summary>
    public int CantidadTotalDe(string codigoProducto)
    {
        string codigo = Validacion.Codigo(codigoProducto, nameof(codigoProducto), "Código del producto");
        int total = 0;
        foreach (LineaPedido linea in _detalle)
        {
            if (linea.CodigoProducto == codigo)
            {
                total += linea.Cantidad;
            }
        }
        return total;
    }

    /// <summary>
    /// Agrega una línea. Solo en estado Reservando.
    /// Se permite el mismo producto desde sedes distintas (línea partida), pero se RECHAZA repetir
    /// la combinación producto + sede de origen: para cambiar la cantidad se elimina y se vuelve a agregar.
    /// </summary>
    public void AgregarLinea(LineaPedido linea)
    {
        Validacion.NoNulo(linea, nameof(linea), "Línea del pedido");
        ExigirEstado(EstadoPedido.Reservando, "agregar líneas a");

        if (_detalle.Contiene(l => l.CodigoProducto == linea.CodigoProducto && l.SedeOrigen == linea.SedeOrigen))
        {
            throw new ArgumentException(
                $"El pedido '{Id}' ya tiene una línea del producto '{linea.CodigoProducto}' desde la sede '{linea.SedeOrigen}'.",
                nameof(linea));
        }
        _detalle.AgregarAlFinal(linea);
    }

    /// <summary>Elimina la línea de un producto aportada por una sede. Devuelve false si no existe. Solo en Reservando.</summary>
    public bool EliminarLinea(string codigoProducto, string sedeOrigen)
    {
        string producto = Validacion.Codigo(codigoProducto, nameof(codigoProducto), "Código del producto");
        string sede = Validacion.Codigo(sedeOrigen, nameof(sedeOrigen), "Sede de origen");
        ExigirEstado(EstadoPedido.Reservando, "eliminar líneas de");
        return _detalle.EliminarPrimero(l => l.CodigoProducto == producto && l.SedeOrigen == sede);
    }

    /// <summary>Reservando → PendienteEntrega. Exige al menos una línea.</summary>
    public void Confirmar()
    {
        ExigirEstado(EstadoPedido.Reservando, "confirmar");
        if (_detalle.EstaVacia)
        {
            throw new InvalidOperationException($"No se puede confirmar el pedido '{Id}' porque no tiene líneas.");
        }
        Estado = EstadoPedido.PendienteEntrega;
    }

    /// <summary>Reservando o PendienteEntrega → Cancelado, registrando el motivo (obligatorio).</summary>
    public void Cancelar(string motivo)
    {
        string motivoValidado = Validacion.TextoRequerido(motivo, nameof(motivo), "Motivo de cancelación");
        if (Estado != EstadoPedido.Reservando && Estado != EstadoPedido.PendienteEntrega)
        {
            throw new TransicionEstadoInvalidaException(Id, Estado, "cancelar");
        }
        MotivoRechazo = motivoValidado;
        Estado = EstadoPedido.Cancelado;
    }

    /// <summary>PendienteEntrega → Entregado, registrando el tiempo de traslado y la fecha de entrega.</summary>
    public void MarcarEntregado(double tiempoTrasladoMinutos, DateTime fechaEntrega)
    {
        if (double.IsNaN(tiempoTrasladoMinutos) || double.IsInfinity(tiempoTrasladoMinutos) || tiempoTrasladoMinutos < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tiempoTrasladoMinutos), tiempoTrasladoMinutos,
                "El tiempo de traslado debe ser un número finito mayor o igual que cero.");
        }
        if (fechaEntrega < FechaCreacion)
        {
            throw new ArgumentException("La fecha de entrega no puede ser anterior a la fecha de creación del pedido.",
                nameof(fechaEntrega));
        }
        ExigirEstado(EstadoPedido.PendienteEntrega, "entregar");

        TiempoTrasladoMinutos = tiempoTrasladoMinutos;
        FechaEntrega = fechaEntrega;
        Estado = EstadoPedido.Entregado;
    }

    /// <summary>Foto del estado actual (estado, motivo, tiempo de traslado y fecha de entrega) para poder revertir un cambio.</summary>
    public EstadoGuardadoPedido CapturarEstado() => new(Estado, MotivoRechazo, TiempoTrasladoMinutos, FechaEntrega);

    /// <summary>
    /// Vuelve a un estado capturado antes con <see cref="CapturarEstado"/>. SOLO para deshacer un cambio cuando no se pudo
    /// guardar en disco (así la memoria nunca queda distinta de lo guardado); no valida transiciones y no debe usarse
    /// para avanzar el pedido: para eso están <see cref="Confirmar"/>, <see cref="Cancelar"/> y <see cref="MarcarEntregado"/>.
    /// </summary>
    public void RestaurarEstado(EstadoGuardadoPedido estadoGuardado)
    {
        Estado = estadoGuardado.Estado;
        MotivoRechazo = estadoGuardado.MotivoRechazo;
        TiempoTrasladoMinutos = estadoGuardado.TiempoTrasladoMinutos;
        FechaEntrega = estadoGuardado.FechaEntrega;
    }

    public override string ToString() => $"{Id} ({Estado}) -> {DestinoEntrega}";

    private void ExigirEstado(EstadoPedido requerido, string operacion)
    {
        if (Estado != requerido)
        {
            throw new TransicionEstadoInvalidaException(Id, Estado, operacion);
        }
    }
}

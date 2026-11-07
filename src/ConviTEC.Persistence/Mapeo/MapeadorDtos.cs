using System;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Ventas;
using ConviTEC.Persistence.Dtos;

namespace ConviTEC.Persistence.Mapeo;

/// <summary>
/// Conversión dominio ⇄ DTO. Al reconstruir (DTO → dominio) se usan los constructores y métodos del
/// dominio, así que cualquier dato inválido del archivo produce ArgumentException / InvalidOperationException
/// y el repositorio puede omitir SOLO ese registro.
/// </summary>
internal static class MapeadorDtos
{
    /// <summary>Texto usado si un pedido cancelado se guardó sin motivo (archivo editado a mano).</summary>
    public const string MotivoNoRegistrado = "(motivo no registrado)";

    // ---------------- Producto ----------------

    public static ProductoDto ADto(Producto producto) => new()
    {
        Codigo = producto.Codigo,
        Nombre = producto.Nombre,
        Descripcion = producto.Descripcion,
        Categoria = producto.Categoria,
        Precio = producto.Precio,
    };

    public static Producto AProducto(ProductoDto? dto)
    {
        if (dto is null)
        {
            throw new ArgumentException("Falta el producto.");
        }
        return new Producto(dto.Codigo!, dto.Nombre!, dto.Descripcion, dto.Categoria!, dto.Precio);
    }

    // ---------------- Inventario local ----------------

    public static ItemInventarioDto ADto(ItemInventario item) => new()
    {
        Producto = ADto(item.Producto),
        Cantidad = item.Cantidad,
        CantidadReservada = item.CantidadReservada,
    };

    public static ItemInventario AItemInventario(ItemInventarioDto dto) =>
        new(AProducto(dto.Producto), dto.Cantidad, dto.CantidadReservada);

    // ---------------- Reservas ----------------

    public static ReservaDto ADto(ReservaInventario reserva)
    {
        LineaReserva[] lineas = reserva.ObtenerLineas();
        var lineasDto = new LineaReservaDto[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            lineasDto[i] = new LineaReservaDto { CodigoProducto = lineas[i].CodigoProducto, Cantidad = lineas[i].Cantidad };
        }

        return new ReservaDto
        {
            IdPedido = reserva.IdPedido,
            SedeCoordinadora = reserva.SedeCoordinadora,
            Estado = reserva.Estado.ToString(),
            Lineas = lineasDto,
            FechaCreacion = reserva.FechaCreacion,
            FechaActualizacion = reserva.FechaActualizacion,
            Motivo = reserva.Motivo,
        };
    }

    public static ReservaInventario AReserva(ReservaDto dto)
    {
        if (!Enum.TryParse(dto.Estado, ignoreCase: true, out EstadoReserva estado) || !Enum.IsDefined(estado))
        {
            throw new ArgumentException($"Estado de reserva desconocido: '{dto.Estado}'.");
        }

        LineaReservaDto?[] lineasDto = dto.Lineas ?? Array.Empty<LineaReservaDto?>();
        var lineas = new LineaReserva[lineasDto.Length];
        for (int i = 0; i < lineasDto.Length; i++)
        {
            LineaReservaDto linea = lineasDto[i] ?? throw new ArgumentException("La reserva contiene una línea nula.");
            lineas[i] = new LineaReserva(linea.CodigoProducto!, linea.Cantidad);
        }
        return ReservaInventario.Restaurar(dto.IdPedido!, dto.SedeCoordinadora!, lineas, estado,
            dto.FechaCreacion, dto.FechaActualizacion, dto.Motivo);
    }

    // ---------------- Pedidos ----------------

    public static PedidoDto ADto(Pedido pedido)
    {
        LineaPedido[] lineas = pedido.ObtenerDetalle();
        var detalle = new LineaPedidoDto[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            detalle[i] = new LineaPedidoDto
            {
                CodigoProducto = lineas[i].CodigoProducto,
                Cantidad = lineas[i].Cantidad,
                PrecioUnitario = lineas[i].PrecioUnitario,
                SedeOrigen = lineas[i].SedeOrigen,
            };
        }

        return new PedidoDto
        {
            Id = pedido.Id,
            FechaCreacion = pedido.FechaCreacion,
            Estado = pedido.Estado.ToString(),
            SedeReceptora = pedido.SedeReceptora,
            DestinoEntrega = pedido.DestinoEntrega,
            Detalle = detalle,
            SedesParticipantes = pedido.ObtenerSedesParticipantes(),
            MontoTotal = pedido.MontoTotal,
            MotivoRechazo = pedido.MotivoRechazo,
            TiempoTrasladoMinutos = pedido.TiempoTrasladoMinutos,
            FechaEntrega = pedido.FechaEntrega,
        };
    }

    /// <summary>
    /// Reconstruye un pedido "reproduciendo" su historia con los métodos del dominio
    /// (crear → agregar líneas → confirmar → entregar/cancelar). Así un archivo editado a mano
    /// no puede producir un pedido en un estado imposible (p. ej. entregado sin fecha).
    /// </summary>
    public static Pedido APedido(PedidoDto dto)
    {
        if (!Enum.TryParse(dto.Estado, ignoreCase: true, out EstadoPedido estado) || !Enum.IsDefined(estado))
        {
            throw new ArgumentException($"Estado de pedido desconocido: '{dto.Estado}'.");
        }

        var pedido = new Pedido(dto.Id!, dto.FechaCreacion, dto.SedeReceptora!, dto.DestinoEntrega!);
        foreach (LineaPedidoDto? linea in dto.Detalle ?? Array.Empty<LineaPedidoDto?>())
        {
            if (linea is null)
            {
                throw new ArgumentException("El pedido contiene una línea nula.");
            }
            pedido.AgregarLinea(new LineaPedido(linea.CodigoProducto!, linea.Cantidad, linea.PrecioUnitario, linea.SedeOrigen!));
        }

        switch (estado)
        {
            case EstadoPedido.Reservando:
                break;
            case EstadoPedido.PendienteEntrega:
                pedido.Confirmar();
                break;
            case EstadoPedido.Entregado:
                if (dto.TiempoTrasladoMinutos is null || dto.FechaEntrega is null)
                {
                    throw new ArgumentException("Un pedido entregado debe tener tiempo de traslado y fecha de entrega.");
                }
                pedido.Confirmar();
                pedido.MarcarEntregado(dto.TiempoTrasladoMinutos.Value, dto.FechaEntrega.Value);
                break;
            case EstadoPedido.Cancelado:
                pedido.Cancelar(string.IsNullOrWhiteSpace(dto.MotivoRechazo) ? MotivoNoRegistrado : dto.MotivoRechazo);
                break;
        }
        return pedido;
    }

    // ---------------- Ventas ----------------

    public static VentaDto ADto(Venta venta)
    {
        LineaVenta[] lineas = venta.ObtenerLineas();
        var lineasDto = new LineaVentaDto[lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            lineasDto[i] = new LineaVentaDto
            {
                CodigoProducto = lineas[i].CodigoProducto,
                NombreProducto = lineas[i].NombreProducto,
                Cantidad = lineas[i].Cantidad,
                PrecioUnitario = lineas[i].PrecioUnitario,
            };
        }

        return new VentaDto
        {
            IdPedido = venta.IdPedido,
            CodigoSede = venta.CodigoSede,
            Fecha = venta.Fecha,
            Lineas = lineasDto,
            MontoTotal = venta.MontoTotal,
        };
    }

    public static Venta AVenta(VentaDto dto)
    {
        LineaVentaDto?[] lineasDto = dto.Lineas ?? Array.Empty<LineaVentaDto?>();
        var lineas = new LineaVenta[lineasDto.Length];
        for (int i = 0; i < lineasDto.Length; i++)
        {
            LineaVentaDto linea = lineasDto[i] ?? throw new ArgumentException("La venta contiene una línea nula.");
            lineas[i] = new LineaVenta(linea.CodigoProducto!, linea.NombreProducto!, linea.Cantidad, linea.PrecioUnitario);
        }
        return new Venta(dto.IdPedido!, dto.CodigoSede!, dto.Fecha, lineas);
    }

    // ---------------- Inventario global ----------------

    public static InventarioRemotoDto ADto(InventarioRemoto inventario)
    {
        ExistenciaRemota[] existencias = inventario.ObtenerExistencias();
        var existenciasDto = new ExistenciaRemotaDto[existencias.Length];
        for (int i = 0; i < existencias.Length; i++)
        {
            existenciasDto[i] = new ExistenciaRemotaDto
            {
                Producto = ADto(existencias[i].Producto),
                CantidadDisponible = existencias[i].CantidadDisponible,
            };
        }

        return new InventarioRemotoDto
        {
            CodigoSede = inventario.CodigoSede,
            FechaActualizacion = inventario.FechaActualizacion,
            Existencias = existenciasDto,
        };
    }

    public static InventarioRemoto AInventarioRemoto(InventarioRemotoDto dto)
    {
        ExistenciaRemotaDto?[] existenciasDto = dto.Existencias ?? Array.Empty<ExistenciaRemotaDto?>();
        var existencias = new ExistenciaRemota[existenciasDto.Length];
        for (int i = 0; i < existenciasDto.Length; i++)
        {
            ExistenciaRemotaDto existencia = existenciasDto[i]
                ?? throw new ArgumentException("El inventario remoto contiene una existencia nula.");
            existencias[i] = new ExistenciaRemota(AProducto(existencia.Producto), existencia.CantidadDisponible);
        }
        return new InventarioRemoto(dto.CodigoSede!, dto.FechaActualizacion, existencias);
    }
}

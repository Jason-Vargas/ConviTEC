using System;
using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Core.Pedidos;

/// <summary>Respuesta de <see cref="ServicioPedidos.RegistrarPedidoAsync"/>: aceptado o rechazado, con explicación.</summary>
public sealed class ResultadoRegistroPedido
{
    private readonly string[] _errores;
    private readonly string[] _advertencias;

    private ResultadoRegistroPedido(bool aceptado, string mensaje, Pedido? pedido, string[] errores, string[] advertencias)
    {
        Aceptado = aceptado;
        Mensaje = mensaje;
        Pedido = pedido;
        _errores = errores;
        _advertencias = advertencias;
    }

    public bool Aceptado { get; }

    /// <summary>Mensaje legible para el usuario.</summary>
    public string Mensaje { get; }

    /// <summary>
    /// El pedido creado: PendienteEntrega si se aceptó, Cancelado (con MotivoRechazo) si se rechazó después de validar.
    /// null si la entrada era inválida (no se llegó a crear el pedido).
    /// </summary>
    public Pedido? Pedido { get; }

    /// <summary>Errores de validación de la entrada (vacío si la entrada era válida).</summary>
    public string[] ObtenerErrores() => Copiar(_errores);

    /// <summary>Avisos de un pedido aceptado (p. ej. una confirmación que quedó pendiente de reenviar).</summary>
    public string[] ObtenerAdvertencias() => Copiar(_advertencias);

    internal static ResultadoRegistroPedido CrearInvalido(string[] errores) =>
        new(false, $"Pedido inválido: {string.Join(" ", errores)}", null, errores, Array.Empty<string>());

    internal static ResultadoRegistroPedido CrearRechazado(Pedido pedido) =>
        new(false, $"Pedido {pedido.Id} rechazado. {pedido.MotivoRechazo}", pedido, Array.Empty<string>(), Array.Empty<string>());

    internal static ResultadoRegistroPedido CrearAceptado(Pedido pedido, string mensaje, string[] advertencias) =>
        new(true, mensaje, pedido, Array.Empty<string>(), advertencias);

    private static string[] Copiar(string[] origen)
    {
        var copia = new string[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = origen[i];
        }
        return copia;
    }
}

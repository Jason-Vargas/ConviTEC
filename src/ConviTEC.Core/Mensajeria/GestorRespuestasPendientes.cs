using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.DataStructures.Arboles;

namespace ConviTEC.Core.Mensajeria;

/// <summary>
/// Patrón petición/respuesta sobre un bus asíncrono: asocia cada solicitud enviada (por su IdMensaje, que viaja como
/// IdCorrelacion en la respuesta) con una tarea que se completa al llegar la respuesta o al vencer el plazo.
/// <para>
/// Uso: <c>var espera = gestor.Registrar(solicitud.IdMensaje, plazo);</c> → publicar la solicitud →
/// <c>MensajeSede? respuesta = await espera;</c> (null = no respondió a tiempo).
/// Se registra ANTES de publicar para no perder una respuesta muy rápida.
/// </para>
/// Las esperas pendientes se guardan en un <see cref="ArbolAVL{TClave,TValor}"/> protegido con candado.
/// </summary>
public sealed class GestorRespuestasPendientes
{
    private sealed class Espera
    {
        public Espera(TaskCompletionSource<MensajeSede?> finalizacion, CancellationTokenSource plazo)
        {
            Finalizacion = finalizacion;
            Plazo = plazo;
        }

        public TaskCompletionSource<MensajeSede?> Finalizacion { get; }

        public CancellationTokenSource Plazo { get; }
    }

    private readonly object _candado = new();
    private readonly ArbolAVL<string, Espera> _pendientes = new();

    /// <summary>Cantidad de solicitudes que esperan respuesta.</summary>
    public int CantidadPendientes
    {
        get
        {
            lock (_candado)
            {
                return _pendientes.Conteo;
            }
        }
    }

    /// <summary>
    /// Registra una espera. La tarea devuelta termina con la respuesta, o con null si vence <paramref name="plazo"/>
    /// o se cancela <paramref name="cancelacion"/>. Lanza ArgumentException si el Id ya está registrado.
    /// </summary>
    public Task<MensajeSede?> Registrar(string idCorrelacion, TimeSpan plazo, CancellationToken cancelacion = default)
    {
        if (string.IsNullOrWhiteSpace(idCorrelacion))
        {
            throw new ArgumentException("El Id de correlación es obligatorio.", nameof(idCorrelacion));
        }
        if (plazo <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(plazo), plazo, "El plazo de espera debe ser positivo.");
        }

        string clave = idCorrelacion.Trim();
        // RunContinuationsAsynchronously: quien completa la tarea (el hilo del consumidor) no ejecuta el código del que espera.
        var finalizacion = new TaskCompletionSource<MensajeSede?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vencimiento = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);

        lock (_candado)
        {
            if (!_pendientes.IntentarInsertar(clave, new Espera(finalizacion, vencimiento)))
            {
                vencimiento.Dispose();
                throw new ArgumentException($"Ya hay una solicitud pendiente con Id '{clave}'.", nameof(idCorrelacion));
            }
        }

        vencimiento.Token.Register(() => Finalizar(clave, null, liberarPlazo: false));
        vencimiento.CancelAfter(plazo);
        return finalizacion.Task;
    }

    /// <summary>
    /// Cancela una espera registrada (p. ej. si la solicitud no se pudo publicar). La tarea termina con null.
    /// Devuelve false si ya no estaba pendiente.
    /// </summary>
    public bool Descartar(string idCorrelacion)
    {
        return !string.IsNullOrWhiteSpace(idCorrelacion) && Finalizar(idCorrelacion.Trim(), null, liberarPlazo: true);
    }

    /// <summary>
    /// Entrega una respuesta recibida. Devuelve false si no hay nadie esperándola
    /// (llegó tarde, después del plazo, o su IdCorrelacion es desconocido).
    /// </summary>
    public bool EntregarRespuesta(MensajeSede respuesta)
    {
        ArgumentNullException.ThrowIfNull(respuesta);
        return respuesta.IdCorrelacion is not null && Finalizar(respuesta.IdCorrelacion, respuesta, liberarPlazo: true);
    }

    /// <param name="liberarPlazo">
    /// false cuando se llama desde el propio vencimiento del plazo: liberar el CancellationTokenSource dentro de su
    /// callback no es seguro (el temporizador ya terminó y el recolector de basura lo limpia).
    /// </param>
    private bool Finalizar(string clave, MensajeSede? resultado, bool liberarPlazo)
    {
        Espera? espera;
        lock (_candado)
        {
            if (!_pendientes.IntentarBuscar(clave, out espera))
            {
                return false;
            }
            _pendientes.Eliminar(clave);
        }

        espera.Finalizacion.TrySetResult(resultado);
        if (liberarPlazo)
        {
            espera.Plazo.Dispose();
        }
        return true;
    }
}

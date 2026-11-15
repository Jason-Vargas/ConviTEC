using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Core.Mensajeria;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;

namespace ConviTEC.Tests.Mensajeria;

/// <summary>
/// "Broker" simulado en memoria que conecta varios <see cref="BusEnMemoria"/> (uno por sede), sin RabbitMQ.
/// Imita lo importante del broker real:
/// <list type="bullet">
/// <item>Mensajes dirigidos solo a la sede destino; difusiones a todas (incluida la emisora, como un fanout).</item>
/// <item>Colas durables: si la sede destino está "apagada" o aún no existe, sus mensajes esperan en orden.</item>
/// <item>Opcionalmente entrega cada mensaje DOS veces (para probar la idempotencia).</item>
/// </list>
/// La entrega es en línea (dentro de PublicarAsync), lo que mantiene el orden y hace las pruebas deterministas.
/// </summary>
internal sealed class RedEnMemoria
{
    private readonly object _candado = new();
    private readonly ArbolAVL<string, BusEnMemoria> _buses = new();
    private readonly ArbolAVL<string, ListaEnlazada<MensajeSede>> _colasHuerfanas = new(); // Sedes que aún no existen.
    private readonly ListaEnlazada<MensajeSede> _historial = new();

    /// <summary>Si es true, cada mensaje se entrega dos veces (simula reentregas de RabbitMQ).</summary>
    public bool DuplicarEntregas { get; set; }

    public BusEnMemoria CrearBus(string sede)
    {
        var bus = new BusEnMemoria(sede.ToUpperInvariant(), this);
        ListaEnlazada<MensajeSede>? pendientes;
        lock (_candado)
        {
            _buses.Insertar(bus.Sede, bus);
            if (_colasHuerfanas.IntentarBuscar(bus.Sede, out pendientes))
            {
                _colasHuerfanas.Eliminar(bus.Sede);
            }
        }
        if (pendientes is not null)
        {
            foreach (MensajeSede mensaje in pendientes)
            {
                bus.Encolar(mensaje);
            }
        }
        return bus;
    }

    /// <summary>Copia de todos los mensajes publicados, en orden.</summary>
    public MensajeSede[] ObtenerHistorial()
    {
        lock (_candado)
        {
            return _historial.ToArray();
        }
    }

    /// <summary>Cantidad de mensajes publicados de un tipo.</summary>
    public int Contar(TipoMensaje tipo, string? sedeDestino = null)
    {
        int total = 0;
        foreach (MensajeSede mensaje in ObtenerHistorial())
        {
            if (mensaje.Tipo == tipo && (sedeDestino is null || mensaje.SedeDestino == sedeDestino))
            {
                total++;
            }
        }
        return total;
    }

    internal async Task EnrutarAsync(MensajeSede mensaje)
    {
        BusEnMemoria[] destinos;
        lock (_candado)
        {
            _historial.AgregarAlFinal(mensaje);
            if (mensaje.SedeDestino is null)
            {
                destinos = _buses.ValoresInOrden();
            }
            else if (_buses.IntentarBuscar(mensaje.SedeDestino, out BusEnMemoria? destino))
            {
                destinos = new[] { destino };
            }
            else
            {
                if (!_colasHuerfanas.IntentarBuscar(mensaje.SedeDestino, out ListaEnlazada<MensajeSede>? cola))
                {
                    cola = new ListaEnlazada<MensajeSede>();
                    _colasHuerfanas.Insertar(mensaje.SedeDestino, cola);
                }
                cola.AgregarAlFinal(mensaje);
                return;
            }
        }

        foreach (BusEnMemoria destino in destinos)
        {
            await destino.EntregarAsync(mensaje).ConfigureAwait(false);
            if (DuplicarEntregas)
            {
                await destino.EntregarAsync(mensaje).ConfigureAwait(false);
            }
        }
    }
}

/// <summary><see cref="IBusMensajes"/> simulado de una sede dentro de una <see cref="RedEnMemoria"/>.</summary>
internal sealed class BusEnMemoria : IBusMensajes
{
    private readonly RedEnMemoria _red;
    private readonly object _candado = new();
    private readonly Cola<MensajeSede> _buzon = new(); // Mensajes retenidos mientras la sede está "apagada".
    private Func<MensajeSede, CancellationToken, Task>? _manejador;
    private bool _recibiendo = true;

    internal BusEnMemoria(string sede, RedEnMemoria red)
    {
        Sede = sede;
        _red = red;
    }

    public string Sede { get; }

    /// <summary>false simula "RabbitMQ caído" para esta sede: publicar lanza ComunicacionNoDisponibleException.</summary>
    public bool EstaConectado { get; set; } = true;

    /// <summary>Mensajes esperando a que la sede vuelva a recibir.</summary>
    public int MensajesRetenidos
    {
        get
        {
            lock (_candado)
            {
                return _buzon.Conteo;
            }
        }
    }

    public void EstablecerManejador(Func<MensajeSede, CancellationToken, Task> manejador) => _manejador = manejador;

    /// <summary>Si devuelve true para un mensaje, publicarlo falla como si el broker se hubiera caído en ese momento.</summary>
    public Func<MensajeSede, bool>? FallarPublicacionSi { get; set; }

    public Task PublicarAsync(MensajeSede mensaje, CancellationToken cancelacion = default)
    {
        if (!EstaConectado || (FallarPublicacionSi?.Invoke(mensaje) ?? false))
        {
            throw new ComunicacionNoDisponibleException($"Bus simulado de {Sede} desconectado.");
        }
        return _red.EnrutarAsync(mensaje);
    }

    /// <summary>Simula que la sede se apaga: sus mensajes quedan en la cola (durable) sin procesarse.</summary>
    public void DetenerRecepcion()
    {
        lock (_candado)
        {
            _recibiendo = false;
        }
    }

    /// <summary>La sede vuelve: procesa en orden todo lo que se acumuló.</summary>
    public async Task ReanudarRecepcionAsync()
    {
        lock (_candado)
        {
            _recibiendo = true;
        }
        while (true)
        {
            MensajeSede? siguiente;
            lock (_candado)
            {
                if (!_buzon.IntentarDesencolar(out siguiente))
                {
                    return;
                }
            }
            await _manejador!(siguiente, CancellationToken.None).ConfigureAwait(false);
        }
    }

    internal void Encolar(MensajeSede mensaje)
    {
        lock (_candado)
        {
            _buzon.Encolar(mensaje);
        }
    }

    internal async Task EntregarAsync(MensajeSede mensaje)
    {
        Func<MensajeSede, CancellationToken, Task>? manejador;
        lock (_candado)
        {
            manejador = _manejador;
            if (!_recibiendo || manejador is null)
            {
                _buzon.Encolar(mensaje);
                return;
            }
        }
        await manejador(mensaje, CancellationToken.None).ConfigureAwait(false);
    }
}

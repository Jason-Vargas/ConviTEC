using System;
using ConviTEC.Core.Red;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Core.Entregas;

/// <summary>
/// Planificador de entregas con el algoritmo VORAZ (greedy) del enunciado:
/// <list type="number">
/// <item>Se parte de la ubicación de la sede.</item>
/// <item>Los pedidos pendientes se agrupan por destino: varios pedidos al mismo destino = una sola visita.</item>
/// <item>Se repite: Dijkstra desde la ubicación actual → se elige el destino pendiente de MENOR tiempo →
/// se "entrega" → la ubicación pasa a ser ese destino → se recalcula.</item>
/// </list>
/// <para>
/// <b>Empates</b> (dos destinos a la misma distancia): gana el destino cuyo pedido más antiguo se creó primero
/// (se atiende antes a quien lleva más tiempo esperando); si persiste el empate, el nombre del destino en orden
/// alfabético ordinal. Así el resultado es determinista.
/// </para>
/// <para>
/// <b>Pedidos no entregables</b>: si el destino no existe en la red o no es alcanzable desde la salida, el pedido
/// se informa en <see cref="RecorridoEntregas.ObtenerNoEntregables"/> con su motivo; nunca se descarta en silencio.
/// </para>
/// <para>
/// <b>Tiempo de traslado de cada pedido (decisión de diseño)</b>: se registra el tiempo del TRAMO con el que se
/// llegó a su destino (desde la parada anterior), no el acumulado desde la sede. Para medir el rendimiento,
/// el tramo representa el costo incremental atribuible a esa entrega; usar el acumulado cargaría a cada pedido
/// el tiempo de las entregas anteriores y contaría varias veces los mismos tramos. La fecha de entrega sí usa
/// el acumulado (salida + minutos acumulados), porque es el momento real de llegada.
/// </para>
/// El planificador no modifica pedidos al planificar; <see cref="RegistrarEntregas"/> aplica el resultado.
/// </summary>
public sealed class PlanificadorEntregas
{
    private readonly GrafoDistribucion _grafo;

    public PlanificadorEntregas(GrafoDistribucion grafo)
    {
        _grafo = grafo ?? throw new ArgumentNullException(nameof(grafo));
    }

    /// <summary>Destino con todos sus pedidos pendientes (una visita).</summary>
    private sealed class GrupoDestino
    {
        public GrupoDestino(int indiceDestino, string destino)
        {
            IndiceDestino = indiceDestino;
            Destino = destino;
        }

        public int IndiceDestino { get; }

        public string Destino { get; }

        public ListaEnlazada<Pedido> Pedidos { get; } = new();

        public DateTime FechaMasAntigua { get; private set; } = DateTime.MaxValue;

        public void Agregar(Pedido pedido)
        {
            Pedidos.AgregarAlFinal(pedido);
            if (pedido.FechaCreacion < FechaMasAntigua)
            {
                FechaMasAntigua = pedido.FechaCreacion;
            }
        }
    }

    // =====================================================================
    // Recorrido completo
    // =====================================================================

    /// <summary>Planifica el recorrido completo saliendo del vértice de la sede indicada.</summary>
    public RecorridoEntregas PlanificarDesdeSede(string codigoSede, Pedido[] pendientes)
    {
        return PlanificarRecorrido(_grafo.ObtenerSede(codigoSede).UbicacionNodo, pendientes);
    }

    /// <summary>
    /// Planifica el recorrido completo. Solo acepta pedidos en estado PendienteEntrega (ArgumentException si no).
    /// Lanza <c>ElementoNoEncontradoException</c> si la ubicación inicial no existe en la red.
    /// </summary>
    public RecorridoEntregas PlanificarRecorrido(string ubicacionInicial, Pedido[] pendientes)
    {
        string inicio = _grafo.ObtenerNombreCanonico(ubicacionInicial);
        var noEntregables = new ListaEnlazada<PedidoNoEntregable>();
        ArbolAVL<int, GrupoDestino> grupos = AgruparPorDestino(pendientes, noEntregables);

        var paradas = new ListaEnlazada<ParadaEntrega>();
        string ubicacionActual = inicio;
        int tiempoAcumulado = 0;

        while (!grupos.EstaVacio)
        {
            ResultadoDijkstra distancias = Dijkstra.Calcular(_grafo, ubicacionActual);
            DescartarInalcanzables(distancias, grupos, noEntregables);
            if (grupos.EstaVacio)
            {
                break;
            }

            GrupoDestino elegido = ElegirMasCercano(distancias, grupos);
            ParadaEntrega parada = CrearParada(paradas.Conteo + 1, distancias, elegido, tiempoAcumulado);
            paradas.AgregarAlFinal(parada);

            tiempoAcumulado = parada.TiempoAcumuladoMinutos;
            ubicacionActual = elegido.Destino;
            grupos.Eliminar(elegido.IndiceDestino);
        }

        return new RecorridoEntregas(inicio, paradas.ToArray(), noEntregables.ToArray());
    }

    // =====================================================================
    // Modo paso a paso
    // =====================================================================

    /// <summary>
    /// Calcula SOLO la próxima parada desde <paramref name="ubicacionActual"/> (un paso del algoritmo voraz).
    /// <paramref name="tiempoAcumuladoPrevio"/> permite que la parada informe el acumulado del recorrido en curso.
    /// </summary>
    public SiguienteEntrega CalcularSiguienteEntrega(string ubicacionActual, Pedido[] pendientes, int tiempoAcumuladoPrevio = 0)
    {
        if (tiempoAcumuladoPrevio < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tiempoAcumuladoPrevio), tiempoAcumuladoPrevio,
                "El tiempo acumulado previo no puede ser negativo.");
        }

        string actual = _grafo.ObtenerNombreCanonico(ubicacionActual);
        var noEntregables = new ListaEnlazada<PedidoNoEntregable>();
        ArbolAVL<int, GrupoDestino> grupos = AgruparPorDestino(pendientes, noEntregables);

        if (pendientes.Length == 0)
        {
            return new SiguienteEntrega(EstadoSiguienteEntrega.SinPendientes, null, Array.Empty<PedidoNoEntregable>());
        }

        if (!grupos.EstaVacio)
        {
            ResultadoDijkstra distancias = Dijkstra.Calcular(_grafo, actual);
            DescartarInalcanzables(distancias, grupos, noEntregables);
            if (!grupos.EstaVacio)
            {
                GrupoDestino elegido = ElegirMasCercano(distancias, grupos);
                ParadaEntrega parada = CrearParada(1, distancias, elegido, tiempoAcumuladoPrevio);
                return new SiguienteEntrega(EstadoSiguienteEntrega.HayEntrega, parada, noEntregables.ToArray());
            }
        }

        return new SiguienteEntrega(EstadoSiguienteEntrega.SinDestinosAlcanzables, null, noEntregables.ToArray());
    }

    // =====================================================================
    // Aplicar el resultado
    // =====================================================================

    /// <summary>
    /// Marca como entregados todos los pedidos del recorrido: TiempoTraslado = tiempo del tramo de su parada
    /// (ver decisión en el resumen de la clase) y FechaEntrega = salida + tiempo acumulado.
    /// Verifica primero que TODOS sigan en PendienteEntrega, para no dejar el recorrido aplicado a medias.
    /// No persiste: el servicio que llama debe guardar los pedidos.
    /// </summary>
    public static void RegistrarEntregas(RecorridoEntregas recorrido, DateTime fechaSalida)
    {
        ArgumentNullException.ThrowIfNull(recorrido);
        RegistrarParadas(recorrido.ObtenerParadas(), fechaSalida);
    }

    /// <summary>Igual que <see cref="RegistrarEntregas"/> pero para una sola parada (modo paso a paso).</summary>
    public static void RegistrarParada(ParadaEntrega parada, DateTime fechaSalida)
    {
        ArgumentNullException.ThrowIfNull(parada);
        RegistrarParadas(new[] { parada }, fechaSalida);
    }

    private static void RegistrarParadas(ParadaEntrega[] paradas, DateTime fechaSalida)
    {
        // Se valida TODO antes de modificar algo: estado y que la llegada no sea anterior a la creación del pedido.
        foreach (ParadaEntrega parada in paradas)
        {
            DateTime llegada = fechaSalida.AddMinutes(parada.TiempoAcumuladoMinutos);
            foreach (Pedido pedido in parada.ObtenerPedidos())
            {
                if (pedido.Estado != EstadoPedido.PendienteEntrega)
                {
                    throw new InvalidOperationException(
                        $"El pedido '{pedido.Id}' cambió a {pedido.Estado} después de planificar; no se aplicó ninguna entrega.");
                }
                if (llegada < pedido.FechaCreacion)
                {
                    throw new ArgumentException(
                        $"La entrega del pedido '{pedido.Id}' ({llegada:g}) sería anterior a su creación ({pedido.FechaCreacion:g}).",
                        nameof(fechaSalida));
                }
            }
        }

        foreach (ParadaEntrega parada in paradas)
        {
            DateTime llegada = fechaSalida.AddMinutes(parada.TiempoAcumuladoMinutos);
            foreach (Pedido pedido in parada.ObtenerPedidos())
            {
                pedido.MarcarEntregado(parada.TiempoTramoMinutos, llegada);
            }
        }
    }

    // =====================================================================
    // Pasos internos del algoritmo
    // =====================================================================

    /// <summary>
    /// Valida los pedidos y los agrupa por vértice destino (AVL por índice del vértice).
    /// Los de destino desconocido van directo a <paramref name="noEntregables"/>.
    /// </summary>
    private ArbolAVL<int, GrupoDestino> AgruparPorDestino(Pedido[] pendientes, ListaEnlazada<PedidoNoEntregable> noEntregables)
    {
        ArgumentNullException.ThrowIfNull(pendientes);
        var grupos = new ArbolAVL<int, GrupoDestino>();
        var idsVistos = new ArbolAVL<string, bool>();

        for (int i = 0; i < pendientes.Length; i++)
        {
            Pedido pedido = pendientes[i] ?? throw new ArgumentException($"El pedido en la posición {i} es nulo.", nameof(pendientes));
            if (pedido.Estado != EstadoPedido.PendienteEntrega)
            {
                throw new ArgumentException(
                    $"El pedido '{pedido.Id}' está en estado {pedido.Estado}; solo se planifican pedidos PendienteEntrega.",
                    nameof(pendientes));
            }
            if (!idsVistos.IntentarInsertar(pedido.Id, true))
            {
                throw new ArgumentException($"El pedido '{pedido.Id}' aparece más de una vez.", nameof(pendientes));
            }

            if (!_grafo.IntentarObtenerIndice(pedido.DestinoEntrega, out int indiceDestino))
            {
                noEntregables.AgregarAlFinal(new PedidoNoEntregable(pedido, MotivoNoEntregable.DestinoDesconocido,
                    $"El destino '{pedido.DestinoEntrega}' no existe en la red de distribución."));
                continue;
            }

            if (!grupos.IntentarBuscar(indiceDestino, out GrupoDestino? grupo))
            {
                grupo = new GrupoDestino(indiceDestino, _grafo.NombreDe(indiceDestino));
                grupos.Insertar(indiceDestino, grupo);
            }
            grupo.Agregar(pedido);
        }
        return grupos;
    }

    /// <summary>Saca de los grupos los destinos sin camino desde el origen de <paramref name="distancias"/>.</summary>
    private static void DescartarInalcanzables(ResultadoDijkstra distancias, ArbolAVL<int, GrupoDestino> grupos,
        ListaEnlazada<PedidoNoEntregable> noEntregables)
    {
        foreach (GrupoDestino grupo in grupos.ValoresInOrden())
        {
            if (distancias.DistanciaA(grupo.IndiceDestino) != GrafoDistribucion.SinArista)
            {
                continue;
            }
            foreach (Pedido pedido in grupo.Pedidos)
            {
                noEntregables.AgregarAlFinal(new PedidoNoEntregable(pedido, MotivoNoEntregable.DestinoInalcanzable,
                    $"No hay ruta desde '{distancias.Origen}' hasta '{grupo.Destino}'."));
            }
            grupos.Eliminar(grupo.IndiceDestino);
        }
    }

    /// <summary>Paso voraz: el grupo de menor tiempo; empates por pedido más antiguo y luego por nombre.</summary>
    private static GrupoDestino ElegirMasCercano(ResultadoDijkstra distancias, ArbolAVL<int, GrupoDestino> grupos)
    {
        GrupoDestino[] candidatos = grupos.ValoresInOrden();
        GrupoDestino mejor = candidatos[0];
        for (int i = 1; i < candidatos.Length; i++)
        {
            if (EsMejor(candidatos[i], mejor, distancias))
            {
                mejor = candidatos[i];
            }
        }
        return mejor;
    }

    private static bool EsMejor(GrupoDestino candidato, GrupoDestino actual, ResultadoDijkstra distancias)
    {
        int tiempoCandidato = distancias.DistanciaA(candidato.IndiceDestino);
        int tiempoActual = distancias.DistanciaA(actual.IndiceDestino);
        if (tiempoCandidato != tiempoActual)
        {
            return tiempoCandidato < tiempoActual;
        }
        if (candidato.FechaMasAntigua != actual.FechaMasAntigua)
        {
            return candidato.FechaMasAntigua < actual.FechaMasAntigua;
        }
        return string.CompareOrdinal(candidato.Destino, actual.Destino) < 0;
    }

    private static ParadaEntrega CrearParada(int numero, ResultadoDijkstra distancias, GrupoDestino grupo, int tiempoAcumuladoPrevio)
    {
        CaminoMasCorto camino = distancias.ObtenerCamino(grupo.Destino);
        int tramo = camino.TiempoMinutos!.Value; // Siempre alcanzable: los inalcanzables ya se descartaron.
        return new ParadaEntrega(numero, distancias.Origen, grupo.Destino, camino.Nodos, tramo,
            tiempoAcumuladoPrevio + tramo, grupo.Pedidos.ToArray());
    }
}

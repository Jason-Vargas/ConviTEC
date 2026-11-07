using System;
using ConviTEC.Core.Inventario;
using ConviTEC.Core.Reservas;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;
using ConviTEC.DataStructures.Ordenamiento;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Pedidos;

namespace ConviTEC.Core.Pedidos;

/// <summary>
/// Decide qué sede aporta cada producto de un pedido. <b>Estrategia</b> (por producto):
/// <list type="number">
/// <item><b>Primero la sede local</b>, todo lo que tenga disponible: no requiere mensajes ni esperar a otra sede.</item>
/// <item>Lo que falte, de las <b>otras sedes alcanzables</b>, de MAYOR a menor disponibilidad (ordenadas con el
/// <see cref="MergeSort"/> propio; empate → código de sede). Tomar primero de la que más tiene minimiza la cantidad de
/// sedes participantes (menos mensajes y menos puntos de falla) y deja holgura en las sedes con poco stock.</item>
/// <item>Si hace falta, la cantidad se <b>parte</b> entre varias sedes (líneas con distinta SedeOrigen).</item>
/// </list>
/// Solo participan sedes conectadas por la red con la sede receptora (la mercadería debe poder trasladarse) y de las
/// que se tienen datos. Si la suma no alcanza para algún producto, el plan es insuficiente y explica qué falta.
/// </summary>
public static class PlanificadorAbastecimiento
{
    private sealed class Candidata
    {
        public Candidata(string sede, int disponible)
        {
            Sede = sede;
            Disponible = disponible;
        }

        public string Sede { get; }

        public int Disponible { get; }
    }

    /// <param name="sedeLocal">Código de la sede receptora.</param>
    /// <param name="lineas">Líneas ya validadas y sin productos repetidos.</param>
    /// <param name="disponibilidades">Disponibilidad global de cada línea (misma posición que <paramref name="lineas"/>).</param>
    /// <param name="esSedeAlcanzable">Indica si una sede remota puede aportar (conectada por la red con la local).</param>
    public static PlanAbastecimiento Planificar(string sedeLocal, LineaSolicitud[] lineas, DisponibilidadProducto[] disponibilidades,
        Predicado<string> esSedeAlcanzable)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(disponibilidades);
        ArgumentNullException.ThrowIfNull(esSedeAlcanzable);
        if (lineas.Length != disponibilidades.Length)
        {
            throw new ArgumentException("Debe haber una disponibilidad por cada línea.", nameof(disponibilidades));
        }

        var lineasPedido = new ListaEnlazada<LineaPedido>();
        var porSede = new ArbolAVL<string, ListaEnlazada<LineaReserva>>();
        var faltantes = new ListaEnlazada<string>();

        for (int i = 0; i < lineas.Length; i++)
        {
            DisponibilidadProducto disponibilidad = disponibilidades[i];
            string codigo = disponibilidad.Producto.Codigo;
            decimal precio = disponibilidad.Producto.Precio;
            int restante = lineas[i].Cantidad;

            // 1. Sede local primero.
            int local = disponibilidad.DisponibleEn(sedeLocal);
            restante -= Tomar(sedeLocal, codigo, precio, restante, local, lineasPedido, porSede);

            // 2. Otras sedes alcanzables, de mayor a menor disponibilidad.
            if (restante > 0)
            {
                foreach (Candidata candidata in OrdenarCandidatas(sedeLocal, disponibilidad, esSedeAlcanzable))
                {
                    restante -= Tomar(candidata.Sede, codigo, precio, restante, candidata.Disponible, lineasPedido, porSede);
                    if (restante == 0)
                    {
                        break;
                    }
                }
            }

            if (restante > 0)
            {
                int alcanzable = lineas[i].Cantidad - restante;
                faltantes.AgregarAlFinal($"{codigo} {disponibilidad.Producto.Nombre} (se piden {lineas[i].Cantidad}, " +
                    $"hay {alcanzable} disponibles en sedes alcanzables)");
            }
        }

        if (!faltantes.EstaVacia)
        {
            return new PlanAbastecimiento(false, $"Disponibilidad global insuficiente: {string.Join("; ", faltantes.ToArray())}.",
                Array.Empty<LineaPedido>(), Array.Empty<AsignacionReserva>(), Array.Empty<string>());
        }

        ParClaveValor<string, ListaEnlazada<LineaReserva>>[] grupos = porSede.RecorridoInOrden();
        var asignaciones = new AsignacionReserva[grupos.Length];
        var sedes = new string[grupos.Length];
        for (int i = 0; i < grupos.Length; i++)
        {
            asignaciones[i] = new AsignacionReserva(grupos[i].Clave, grupos[i].Valor.ToArray());
            sedes[i] = grupos[i].Clave;
        }
        return new PlanAbastecimiento(true, null, lineasPedido.ToArray(), asignaciones, sedes);
    }

    /// <summary>Toma hasta <paramref name="restante"/> unidades de una sede; devuelve cuántas tomó.</summary>
    private static int Tomar(string sede, string codigo, decimal precio, int restante, int disponible,
        ListaEnlazada<LineaPedido> lineasPedido, ArbolAVL<string, ListaEnlazada<LineaReserva>> porSede)
    {
        int tomar = disponible < restante ? disponible : restante;
        if (tomar <= 0)
        {
            return 0;
        }

        lineasPedido.AgregarAlFinal(new LineaPedido(codigo, tomar, precio, sede));
        if (!porSede.IntentarBuscar(sede, out ListaEnlazada<LineaReserva>? reservas))
        {
            reservas = new ListaEnlazada<LineaReserva>();
            porSede.Insertar(sede, reservas);
        }
        reservas.AgregarAlFinal(new LineaReserva(codigo, tomar));
        return tomar;
    }

    private static Candidata[] OrdenarCandidatas(string sedeLocal, DisponibilidadProducto disponibilidad, Predicado<string> esSedeAlcanzable)
    {
        var candidatas = new ListaEnlazada<Candidata>();
        foreach (DisponibilidadSede sede in disponibilidad.ObtenerPorSede())
        {
            if (sede.CodigoSede != sedeLocal && sede.TieneDatos && sede.Disponible > 0 && esSedeAlcanzable(sede.CodigoSede))
            {
                candidatas.AgregarAlFinal(new Candidata(sede.CodigoSede, sede.Disponible));
            }
        }

        Candidata[] ordenadas = candidatas.ToArray();
        MergeSort.Ordenar(ordenadas, Comparadores.Luego(
            Comparadores.Invertir(Comparadores.PorClave<Candidata, int>(c => c.Disponible)),   // Mayor disponibilidad primero.
            Comparadores.PorClave<Candidata, string>(c => c.Sede)));                          // Empate: código de sede.
        return ordenadas;
    }
}

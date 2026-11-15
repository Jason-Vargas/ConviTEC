using System;
using ConviTEC.Core.Red;
using ConviTEC.Domain.Pedidos;
using ConviTEC.Domain.Red;
using ConviTEC.Domain.Sedes;

namespace ConviTEC.Tests.Core;

/// <summary>Red oficial del enunciado (15 rutas, 4 sedes) y utilidades para crear pedidos de prueba.</summary>
internal static class RedDePrueba
{
    public static readonly DateTime FechaBase = new(2026, 11, 7, 8, 0, 0);

    public static GrafoDistribucion CrearRedOficial()
    {
        var grafo = new GrafoDistribucion();
        (string Id, string Origen, string Destino, int Tiempo)[] rutas =
        {
            ("R01", "Liberia", "Cañas", 65),
            ("R02", "Puntarenas", "Orotina", 45),
            ("R03", "Puntarenas", "Alajuela", 80),
            ("R04", "Orotina", "Alajuela", 55),
            ("R05", "Alajuela", "San José", 35),
            ("R06", "Alajuela", "Heredia", 20),
            ("R07", "San José", "Heredia", 20),
            ("R08", "San José", "Cartago", 45),
            ("R09", "Cartago", "Paraíso", 15),
            ("R10", "Paraíso", "Turrialba", 45),
            ("R11", "San José", "Guápiles", 70),
            ("R12", "Guápiles", "Siquirres", 55),
            ("R13", "Siquirres", "Limón", 65),
            ("R14", "Turrialba", "Limón", 75),
            ("R15", "Guápiles", "Turrialba", 80),
        };
        foreach ((string id, string origen, string destino, int tiempo) in rutas)
        {
            grafo.AgregarRuta(new Ruta(id, origen, destino, tiempo));
        }

        grafo.RegistrarSede(new Sede("LIB", "Liberia", "Liberia"));
        grafo.RegistrarSede(new Sede("ALA", "Alajuela", "Alajuela"));
        grafo.RegistrarSede(new Sede("SJO", "San José", "San José"));
        grafo.RegistrarSede(new Sede("LIM", "Limón", "Limón"));
        return grafo;
    }

    /// <summary>Pedido confirmado (PendienteEntrega) con una línea, listo para planificar.</summary>
    public static Pedido CrearPendiente(string id, string destino, DateTime? fechaCreacion = null)
    {
        var pedido = new Pedido(id, fechaCreacion ?? FechaBase, "SJO", destino);
        pedido.AgregarLinea(new LineaPedido("P001", 1, 1000m, "SJO"));
        pedido.Confirmar();
        return pedido;
    }
}

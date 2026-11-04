using System;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Monticulos;

namespace ConviTEC.Tests.DataStructures;

public class MonticuloMinimoTests
{
    [Fact]
    public void MonticuloNuevo_EstaVacio()
    {
        var monticulo = new MonticuloMinimo<string>();

        Assert.True(monticulo.EstaVacio);
        Assert.Equal(0, monticulo.Conteo);
    }

    [Fact]
    public void MonticuloVacio_ConsultasLanzanEstructuraVacia()
    {
        var monticulo = new MonticuloMinimo<string>();

        var excepcion = Assert.Throws<EstructuraVaciaException>(() => monticulo.ExtraerMinimo());
        Assert.Equal("MonticuloMinimo", excepcion.NombreEstructura);
        Assert.Throws<EstructuraVaciaException>(() => monticulo.VerMinimo());
        Assert.Throws<EstructuraVaciaException>(() => monticulo.PrioridadMinima());
        Assert.False(monticulo.IntentarExtraerMinimo(out _, out double prioridad));
        Assert.True(double.IsNaN(prioridad));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void CapacidadInicialInvalida_Lanza(int capacidad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MonticuloMinimo<int>(capacidad));
    }

    [Fact]
    public void PrioridadNaN_SeRechaza()
    {
        var monticulo = new MonticuloMinimo<string>();

        Assert.Throws<ArgumentException>(() => monticulo.Insertar("x", double.NaN));
        Assert.True(monticulo.EstaVacio);
    }

    [Fact]
    public void ExtraeEnOrdenDePrioridad()
    {
        var monticulo = new MonticuloMinimo<string>();
        monticulo.Insertar("Limón", 160);
        monticulo.Insertar("Alajuela", 20);
        monticulo.Insertar("Liberia", 218);
        monticulo.Insertar("San José", 0);

        Assert.Equal("San José", monticulo.VerMinimo());
        Assert.Equal(0, monticulo.PrioridadMinima());
        Assert.Equal("San José", monticulo.ExtraerMinimo());
        Assert.Equal("Alajuela", monticulo.ExtraerMinimo(out double prioridad));
        Assert.Equal(20, prioridad);
        Assert.Equal("Limón", monticulo.ExtraerMinimo());
        Assert.Equal("Liberia", monticulo.ExtraerMinimo());
        Assert.True(monticulo.EstaVacio);
    }

    [Fact]
    public void PrioridadesDuplicadasEInfinito_SeAdmiten()
    {
        var monticulo = new MonticuloMinimo<int>();
        monticulo.Insertar(1, 5);
        monticulo.Insertar(2, 5);
        monticulo.Insertar(3, double.PositiveInfinity);
        monticulo.Insertar(4, 1);

        Assert.Equal(4, monticulo.ExtraerMinimo());
        monticulo.ExtraerMinimo(out double p1);
        monticulo.ExtraerMinimo(out double p2);
        Assert.Equal(5, p1);
        Assert.Equal(5, p2);
        Assert.Equal(3, monticulo.ExtraerMinimo(out double p3));
        Assert.True(double.IsPositiveInfinity(p3));
    }

    [Fact]
    public void MismoElementoConDistintasPrioridades_EstiloDijkstraPerezoso()
    {
        var monticulo = new MonticuloMinimo<string>();
        monticulo.Insertar("LIM", 345);
        monticulo.Insertar("LIM", 180); // Distancia mejorada: la entrada vieja queda obsoleta.

        Assert.Equal("LIM", monticulo.ExtraerMinimo(out double primera));
        Assert.Equal(180, primera);
        Assert.Equal("LIM", monticulo.ExtraerMinimo(out double obsoleta));
        Assert.Equal(345, obsoleta);
    }

    [Fact]
    public void Crece_AlSuperarLaCapacidad()
    {
        var monticulo = new MonticuloMinimo<int>(2);
        for (int i = 0; i < 100; i++)
        {
            monticulo.Insertar(i, 100 - i);
        }

        Assert.Equal(100, monticulo.Conteo);
        Assert.True(monticulo.Capacidad >= 100);
        Assert.True(monticulo.VerificarInvariantes());
        Assert.Equal(99, monticulo.VerMinimo());
    }

    [Fact]
    public void Limpiar_VaciaYPermiteReutilizar()
    {
        var monticulo = new MonticuloMinimo<int>();
        monticulo.Insertar(1, 1);
        monticulo.Insertar(2, 2);
        monticulo.Limpiar();

        Assert.True(monticulo.EstaVacio);
        monticulo.Insertar(3, 3);
        Assert.Equal(3, monticulo.ExtraerMinimo());
    }

    [Fact]
    public void MuchasOperacionesAleatorias_ExtraccionNoDecreciente()
    {
        var aleatorio = new Random(2024);
        var monticulo = new MonticuloMinimo<int>();
        for (int i = 0; i < 5000; i++)
        {
            monticulo.Insertar(i, aleatorio.Next(0, 1000));
            if (i % 3 == 0)
            {
                monticulo.ExtraerMinimo();
            }
        }
        Assert.True(monticulo.VerificarInvariantes());

        double anterior = double.NegativeInfinity;
        while (monticulo.IntentarExtraerMinimo(out _, out double prioridad))
        {
            Assert.True(prioridad >= anterior);
            anterior = prioridad;
        }
        Assert.True(monticulo.EstaVacio);
    }
}

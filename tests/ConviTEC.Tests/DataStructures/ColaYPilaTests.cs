using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;

namespace ConviTEC.Tests.DataStructures;

public class ColaTests
{
    [Fact]
    public void ColaNueva_EstaVacia()
    {
        var cola = new Cola<int>();

        Assert.True(cola.EstaVacia);
        Assert.Equal(0, cola.Conteo);
        Assert.Empty(cola.ToArray());
    }

    [Fact]
    public void ColaVacia_DesencolarYFrenteLanzanEstructuraVacia()
    {
        var cola = new Cola<string>();

        var excepcion = Assert.Throws<EstructuraVaciaException>(() => cola.Desencolar());
        Assert.Equal("Cola", excepcion.NombreEstructura);
        Assert.Throws<EstructuraVaciaException>(() => cola.Frente());
    }

    [Fact]
    public void ColaVacia_MetodosIntentarDevuelvenFalse()
    {
        var cola = new Cola<int>();

        Assert.False(cola.IntentarDesencolar(out _));
        Assert.False(cola.IntentarVerFrente(out _));
    }

    [Fact]
    public void Cola_RespetaOrdenFIFO()
    {
        var cola = new Cola<int>();
        cola.Encolar(1);
        cola.Encolar(2);
        cola.Encolar(3);

        Assert.Equal(1, cola.Frente());
        Assert.Equal(1, cola.Desencolar());
        Assert.Equal(2, cola.Desencolar());
        Assert.Equal(3, cola.Desencolar());
        Assert.True(cola.EstaVacia);
    }

    [Fact]
    public void Frente_NoExtraeElElemento()
    {
        var cola = new Cola<int>();
        cola.Encolar(5);

        Assert.Equal(5, cola.Frente());
        Assert.Equal(1, cola.Conteo);
        Assert.True(cola.IntentarVerFrente(out int frente));
        Assert.Equal(5, frente);
    }

    [Fact]
    public void Cola_VaciarYReutilizar()
    {
        // Verifica que al vaciarse se reinicia la referencia al final.
        var cola = new Cola<int>();
        cola.Encolar(1);
        cola.Desencolar();
        cola.Encolar(2);
        cola.Encolar(3);

        Assert.Equal(new[] { 2, 3 }, cola.ToArray());
    }

    [Fact]
    public void Cola_IntercalarOperaciones()
    {
        var cola = new Cola<int>();
        cola.Encolar(1);
        cola.Encolar(2);
        Assert.True(cola.IntentarDesencolar(out int primero));
        cola.Encolar(3);

        Assert.Equal(1, primero);
        Assert.Equal(new[] { 2, 3 }, cola.ToArray());
        Assert.Equal(2, cola.Conteo);
    }

    [Fact]
    public void Cola_LimpiarLaVacia()
    {
        var cola = new Cola<int>();
        cola.Encolar(1);
        cola.Encolar(2);
        cola.Limpiar();

        Assert.True(cola.EstaVacia);
        Assert.Throws<EstructuraVaciaException>(() => cola.Desencolar());
    }

    [Fact]
    public void Cola_MuchosElementos()
    {
        var cola = new Cola<int>();
        for (int i = 0; i < 10_000; i++)
        {
            cola.Encolar(i);
        }
        for (int i = 0; i < 10_000; i++)
        {
            Assert.Equal(i, cola.Desencolar());
        }
        Assert.True(cola.EstaVacia);
    }
}

public class PilaTests
{
    [Fact]
    public void PilaNueva_EstaVacia()
    {
        var pila = new Pila<int>();

        Assert.True(pila.EstaVacia);
        Assert.Equal(0, pila.Conteo);
        Assert.Empty(pila.ToArray());
    }

    [Fact]
    public void PilaVacia_DesapilarYCimaLanzanEstructuraVacia()
    {
        var pila = new Pila<int>();

        var excepcion = Assert.Throws<EstructuraVaciaException>(() => pila.Desapilar());
        Assert.Equal("Pila", excepcion.NombreEstructura);
        Assert.Throws<EstructuraVaciaException>(() => pila.Cima());
        Assert.False(pila.IntentarDesapilar(out _));
        Assert.False(pila.IntentarVerCima(out _));
    }

    [Fact]
    public void Pila_RespetaOrdenLIFO()
    {
        var pila = new Pila<string>();
        pila.Apilar("a");
        pila.Apilar("b");
        pila.Apilar("c");

        Assert.Equal("c", pila.Cima());
        Assert.Equal(new[] { "c", "b", "a" }, pila.ToArray());
        Assert.Equal("c", pila.Desapilar());
        Assert.Equal("b", pila.Desapilar());
        Assert.Equal("a", pila.Desapilar());
        Assert.True(pila.EstaVacia);
    }

    [Fact]
    public void Cima_NoExtraeElElemento()
    {
        var pila = new Pila<int>();
        pila.Apilar(7);

        Assert.Equal(7, pila.Cima());
        Assert.True(pila.IntentarVerCima(out int cima));
        Assert.Equal(7, cima);
        Assert.Equal(1, pila.Conteo);
    }

    [Fact]
    public void Pila_LimpiarYReutilizar()
    {
        var pila = new Pila<int>();
        pila.Apilar(1);
        pila.Apilar(2);
        pila.Limpiar();
        Assert.True(pila.EstaVacia);

        pila.Apilar(3);
        Assert.True(pila.IntentarDesapilar(out int valor));
        Assert.Equal(3, valor);
    }

    [Fact]
    public void Pila_PermiteDuplicados()
    {
        var pila = new Pila<int>();
        pila.Apilar(1);
        pila.Apilar(1);

        Assert.Equal(2, pila.Conteo);
        Assert.Equal(new[] { 1, 1 }, pila.ToArray());
    }
}

using System;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;

namespace ConviTEC.Tests.DataStructures;

public class ListaEnlazadaTests
{
    private static ListaEnlazada<int> CrearLista(params int[] valores)
    {
        var lista = new ListaEnlazada<int>();
        foreach (int valor in valores)
        {
            lista.AgregarAlFinal(valor);
        }
        return lista;
    }

    // ---------------- Lista vacía ----------------

    [Fact]
    public void ListaNueva_EstaVaciaYConteoCero()
    {
        var lista = new ListaEnlazada<string>();

        Assert.True(lista.EstaVacia);
        Assert.Equal(0, lista.Conteo);
        Assert.Empty(lista.ToArray());
    }

    [Fact]
    public void ListaVacia_ObtenerLanzaArgumentOutOfRange()
    {
        var lista = new ListaEnlazada<int>();

        Assert.Throws<ArgumentOutOfRangeException>(() => lista.Obtener(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => lista[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => lista.EliminarEn(0));
    }

    [Fact]
    public void ListaVacia_BusquedasDevuelvenResultadosControlados()
    {
        var lista = new ListaEnlazada<int>();

        Assert.Equal(-1, lista.IndiceDe(x => x == 1));
        Assert.False(lista.Contiene(x => x == 1));
        Assert.False(lista.IntentarBuscar(x => x == 1, out _));
        Assert.False(lista.Eliminar(1));
        Assert.Equal(0, lista.EliminarTodos(x => true));
        Assert.Throws<ElementoNoEncontradoException>(() => lista.Buscar(x => x == 1));
    }

    [Fact]
    public void ListaVacia_ForeachNoIteraNada()
    {
        var lista = new ListaEnlazada<int>();
        int iteraciones = 0;
        foreach (int _ in lista)
        {
            iteraciones++;
        }
        Assert.Equal(0, iteraciones);
    }

    // ---------------- Agregar / insertar ----------------

    [Fact]
    public void AgregarAlFinal_MantieneOrdenDeInsercion()
    {
        var lista = CrearLista(1, 2, 3);

        Assert.Equal(new[] { 1, 2, 3 }, lista.ToArray());
        Assert.Equal(3, lista.Conteo);
        Assert.False(lista.EstaVacia);
    }

    [Fact]
    public void AgregarAlInicio_InsertaAlPrincipio()
    {
        var lista = CrearLista(2, 3);
        lista.AgregarAlInicio(1);

        Assert.Equal(new[] { 1, 2, 3 }, lista.ToArray());
    }

    [Fact]
    public void Insertar_EnInicioMedioYFinal()
    {
        var lista = CrearLista(2, 4);
        lista.Insertar(0, 1);
        lista.Insertar(2, 3);
        lista.Insertar(4, 5);

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, lista.ToArray());
    }

    [Fact]
    public void Insertar_EnListaVaciaEnIndiceCero()
    {
        var lista = new ListaEnlazada<int>();
        lista.Insertar(0, 7);

        Assert.Equal(new[] { 7 }, lista.ToArray());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void Insertar_IndiceInvalido_Lanza(int indice)
    {
        var lista = CrearLista(1, 2, 3);

        Assert.Throws<ArgumentOutOfRangeException>(() => lista.Insertar(indice, 9));
        Assert.Equal(3, lista.Conteo);
    }

    [Fact]
    public void Duplicados_SePermitenEnLaLista()
    {
        var lista = CrearLista(5, 5, 5);

        Assert.Equal(3, lista.Conteo);
        Assert.Equal(new[] { 5, 5, 5 }, lista.ToArray());
    }

    // ---------------- Obtener / indexador ----------------

    [Fact]
    public void Obtener_DevuelveElementoEnPosicion()
    {
        var lista = CrearLista(10, 20, 30);

        Assert.Equal(10, lista.Obtener(0));
        Assert.Equal(20, lista[1]);
        Assert.Equal(30, lista.Obtener(2));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(100)]
    public void Obtener_IndiceFueraDeRango_Lanza(int indice)
    {
        var lista = CrearLista(10, 20, 30);

        Assert.Throws<ArgumentOutOfRangeException>(() => lista.Obtener(indice));
    }

    [Fact]
    public void Indexador_AsignaValor()
    {
        var lista = CrearLista(1, 2, 3);
        lista[1] = 99;

        Assert.Equal(new[] { 1, 99, 3 }, lista.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => lista[3] = 0);
    }

    // ---------------- Eliminar ----------------

    [Fact]
    public void EliminarEn_PrimeroMedioYUltimo()
    {
        var lista = CrearLista(1, 2, 3, 4, 5);

        Assert.Equal(1, lista.EliminarEn(0));
        Assert.Equal(3, lista.EliminarEn(1));
        Assert.Equal(5, lista.EliminarEn(2));
        Assert.Equal(new[] { 2, 4 }, lista.ToArray());
    }

    [Fact]
    public void EliminarUltimo_PermiteSeguirAgregandoAlFinal()
    {
        // Verifica que la referencia a la cola se actualiza correctamente.
        var lista = CrearLista(1, 2, 3);
        lista.EliminarEn(2);
        lista.AgregarAlFinal(4);

        Assert.Equal(new[] { 1, 2, 4 }, lista.ToArray());
    }

    [Fact]
    public void EliminarUnicoElemento_DejaListaVaciaYReutilizable()
    {
        var lista = CrearLista(1);
        Assert.True(lista.Eliminar(1));

        Assert.True(lista.EstaVacia);
        lista.AgregarAlFinal(2);
        Assert.Equal(new[] { 2 }, lista.ToArray());
    }

    [Fact]
    public void Eliminar_SoloPrimeraAparicionDeDuplicado()
    {
        var lista = CrearLista(1, 2, 1, 3);

        Assert.True(lista.Eliminar(1));
        Assert.Equal(new[] { 2, 1, 3 }, lista.ToArray());
    }

    [Fact]
    public void Eliminar_ElementoInexistente_DevuelveFalse()
    {
        var lista = CrearLista(1, 2, 3);

        Assert.False(lista.Eliminar(42));
        Assert.Equal(3, lista.Conteo);
    }

    [Fact]
    public void EliminarPrimero_ConPredicado()
    {
        var lista = CrearLista(1, 2, 3, 4);

        Assert.True(lista.EliminarPrimero(x => x % 2 == 0));
        Assert.Equal(new[] { 1, 3, 4 }, lista.ToArray());
    }

    [Fact]
    public void EliminarTodos_EliminaCoincidenciasIncluidosExtremos()
    {
        var lista = CrearLista(2, 1, 2, 3, 2);

        int eliminados = lista.EliminarTodos(x => x == 2);

        Assert.Equal(3, eliminados);
        Assert.Equal(new[] { 1, 3 }, lista.ToArray());
        lista.AgregarAlFinal(9);
        Assert.Equal(new[] { 1, 3, 9 }, lista.ToArray());
    }

    [Fact]
    public void EliminarTodos_TodosLosElementos_DejaListaVacia()
    {
        var lista = CrearLista(1, 2, 3);

        Assert.Equal(3, lista.EliminarTodos(x => true));
        Assert.True(lista.EstaVacia);
        lista.AgregarAlFinal(4);
        Assert.Equal(new[] { 4 }, lista.ToArray());
    }

    // ---------------- Búsquedas ----------------

    [Fact]
    public void Buscar_DevuelvePrimeraCoincidencia()
    {
        var lista = new ListaEnlazada<string>();
        lista.AgregarAlFinal("arroz");
        lista.AgregarAlFinal("azucar");
        lista.AgregarAlFinal("cafe");

        Assert.Equal("azucar", lista.Buscar(x => x.StartsWith("az", StringComparison.Ordinal)));
        Assert.Equal(1, lista.IndiceDe(x => x.StartsWith("az", StringComparison.Ordinal)));
        Assert.True(lista.IntentarBuscar(x => x == "cafe", out string? encontrado));
        Assert.Equal("cafe", encontrado);
    }

    [Fact]
    public void Buscar_Inexistente_LanzaElementoNoEncontrado()
    {
        var lista = CrearLista(1, 2, 3);

        Assert.Throws<ElementoNoEncontradoException>(() => lista.Buscar(x => x > 10));
        Assert.False(lista.IntentarBuscar(x => x > 10, out int valor));
        Assert.Equal(0, valor);
    }

    [Fact]
    public void BuscarTodos_DevuelveNuevaListaConCoincidencias()
    {
        var lista = CrearLista(1, 2, 3, 4, 5, 6);

        ListaEnlazada<int> pares = lista.BuscarTodos(x => x % 2 == 0);

        Assert.Equal(new[] { 2, 4, 6 }, pares.ToArray());
        Assert.Equal(6, lista.Conteo); // La original no cambia.
    }

    [Fact]
    public void PredicadoNulo_LanzaArgumentNull()
    {
        var lista = CrearLista(1);

        Assert.Throws<ArgumentNullException>(() => lista.Buscar(null!));
        Assert.Throws<ArgumentNullException>(() => lista.IndiceDe(null!));
        Assert.Throws<ArgumentNullException>(() => lista.EliminarPrimero(null!));
        Assert.Throws<ArgumentNullException>(() => lista.EliminarTodos(null!));
        Assert.Throws<ArgumentNullException>(() => lista.BuscarTodos(null!));
    }

    // ---------------- Recorrido ----------------

    [Fact]
    public void Foreach_RecorreEnOrden()
    {
        var lista = CrearLista(3, 1, 2);
        var recorridos = new ListaEnlazada<int>();

        foreach (int valor in lista)
        {
            recorridos.AgregarAlFinal(valor);
        }

        Assert.Equal(new[] { 3, 1, 2 }, recorridos.ToArray());
    }

    [Fact]
    public void Foreach_ModificarDuranteRecorrido_LanzaInvalidOperation()
    {
        var lista = CrearLista(1, 2, 3);

        Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (int valor in lista)
            {
                lista.AgregarAlFinal(valor);
            }
        });
    }

    [Fact]
    public void Limpiar_VaciaLaLista()
    {
        var lista = CrearLista(1, 2, 3);
        lista.Limpiar();

        Assert.True(lista.EstaVacia);
        Assert.Empty(lista.ToArray());
    }

    [Fact]
    public void MuchasInserciones_ConteoYOrdenCorrectos()
    {
        var lista = new ListaEnlazada<int>();
        for (int i = 0; i < 10_000; i++)
        {
            lista.AgregarAlFinal(i);
        }

        int[] arreglo = lista.ToArray();
        Assert.Equal(10_000, lista.Conteo);
        for (int i = 0; i < arreglo.Length; i++)
        {
            Assert.Equal(i, arreglo[i]);
        }
    }
}

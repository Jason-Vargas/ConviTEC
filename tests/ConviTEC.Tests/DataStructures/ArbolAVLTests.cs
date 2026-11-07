using System;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.DataStructures.Comun;

namespace ConviTEC.Tests.DataStructures;

public class ArbolAVLTests
{
    /// <summary>Cota teórica de altura de un AVL: h &lt; 1.4405 · log2(n + 2) - 0.3277.</summary>
    private static double AlturaMaximaAVL(int n) => 1.4405 * Math.Log2(n + 2) - 0.3277;

    // ---------------- Árbol vacío ----------------

    [Fact]
    public void ArbolNuevo_EstaVacio()
    {
        var arbol = new ArbolAVL<int, string>();

        Assert.True(arbol.EstaVacio);
        Assert.Equal(0, arbol.Conteo);
        Assert.Equal(0, arbol.Altura);
        Assert.Empty(arbol.RecorridoInOrden());
        Assert.Empty(arbol.ClavesInOrden());
        Assert.True(arbol.VerificarInvariantes());
    }

    [Fact]
    public void ArbolVacio_OperacionesSobreClaveInexistente()
    {
        var arbol = new ArbolAVL<int, string>();

        Assert.Throws<ElementoNoEncontradoException>(() => arbol.Buscar(1));
        Assert.Throws<ElementoNoEncontradoException>(() => arbol.Actualizar(1, "x"));
        Assert.False(arbol.IntentarBuscar(1, out _));
        Assert.False(arbol.ContieneClave(1));
        Assert.False(arbol.Eliminar(1));
    }

    // ---------------- Inserción y búsqueda ----------------

    [Fact]
    public void Insertar_YBuscar()
    {
        var arbol = new ArbolAVL<string, decimal>();
        arbol.Insertar("P002", 1600m);
        arbol.Insertar("P001", 1350m);
        arbol.Insertar("P003", 3200m);

        Assert.Equal(3, arbol.Conteo);
        Assert.Equal(1350m, arbol.Buscar("P001"));
        Assert.True(arbol.IntentarBuscar("P003", out decimal precio));
        Assert.Equal(3200m, precio);
        Assert.True(arbol.ContieneClave("P002"));
        Assert.False(arbol.ContieneClave("P999"));
    }

    [Fact]
    public void Buscar_ClaveInexistente_LanzaConMensajeClaro()
    {
        var arbol = new ArbolAVL<string, int>();
        arbol.Insertar("P001", 1);

        var excepcion = Assert.Throws<ElementoNoEncontradoException>(() => arbol.Buscar("P404"));
        Assert.Contains("P404", excepcion.Message);
    }

    [Fact]
    public void ClaveNula_SeRechaza()
    {
        var arbol = new ArbolAVL<string, int>();

        Assert.Throws<ArgumentNullException>(() => arbol.Insertar(null!, 1));
        Assert.Throws<ArgumentNullException>(() => arbol.Buscar(null!));
        Assert.Throws<ArgumentNullException>(() => arbol.ContieneClave(null!));
        Assert.Throws<ArgumentNullException>(() => arbol.Eliminar(null!));
    }

    // ---------------- Duplicados ----------------

    [Fact]
    public void Insertar_ClaveDuplicada_LanzaYNoModifica()
    {
        var arbol = new ArbolAVL<string, int>();
        arbol.Insertar("P001", 10);

        var excepcion = Assert.Throws<ClaveDuplicadaException>(() => arbol.Insertar("P001", 99));

        Assert.Equal("P001", excepcion.Clave);
        Assert.Equal(1, arbol.Conteo);
        Assert.Equal(10, arbol.Buscar("P001"));
    }

    [Fact]
    public void IntentarInsertar_ClaveDuplicada_DevuelveFalse()
    {
        var arbol = new ArbolAVL<int, string>();

        Assert.True(arbol.IntentarInsertar(1, "uno"));
        Assert.False(arbol.IntentarInsertar(1, "otro"));
        Assert.Equal("uno", arbol.Buscar(1));
        Assert.Equal(1, arbol.Conteo);
    }

    [Fact]
    public void InsertarOActualizar_InsertaOReemplaza()
    {
        var arbol = new ArbolAVL<int, string>();

        Assert.True(arbol.InsertarOActualizar(1, "uno"));
        Assert.False(arbol.InsertarOActualizar(1, "UNO"));
        Assert.Equal("UNO", arbol.Buscar(1));
        Assert.Equal(1, arbol.Conteo);
    }

    // ---------------- Actualizar ----------------

    [Fact]
    public void Actualizar_ClaveExistente_CambiaValor()
    {
        var arbol = new ArbolAVL<string, int>();
        arbol.Insertar("P001", 10);
        arbol.Actualizar("P001", 25);

        Assert.Equal(25, arbol.Buscar("P001"));
        Assert.Equal(1, arbol.Conteo);
    }

    [Fact]
    public void Actualizar_ClaveInexistente_LanzaYNoInserta()
    {
        var arbol = new ArbolAVL<string, int>();
        arbol.Insertar("P001", 10);

        Assert.Throws<ElementoNoEncontradoException>(() => arbol.Actualizar("P002", 5));
        Assert.Equal(1, arbol.Conteo);
        Assert.False(arbol.ContieneClave("P002"));
    }

    // ---------------- Rotaciones ----------------

    [Theory]
    [InlineData(new[] { 1, 2, 3 })] // Derecha-Derecha -> rotación izquierda
    [InlineData(new[] { 3, 2, 1 })] // Izquierda-Izquierda -> rotación derecha
    [InlineData(new[] { 3, 1, 2 })] // Izquierda-Derecha -> rotación doble
    [InlineData(new[] { 1, 3, 2 })] // Derecha-Izquierda -> rotación doble
    public void TresInserciones_CualquierCaso_QuedaBalanceadoConAlturaDos(int[] claves)
    {
        var arbol = new ArbolAVL<int, int>();
        foreach (int clave in claves)
        {
            arbol.Insertar(clave, clave * 10);
        }

        Assert.Equal(2, arbol.Altura);
        Assert.True(arbol.VerificarInvariantes());
        Assert.Equal(new[] { 1, 2, 3 }, arbol.ClavesInOrden());
    }

    // ---------------- Recorrido ----------------

    [Fact]
    public void RecorridoInOrden_DevuelveParesOrdenadosPorClave()
    {
        var arbol = new ArbolAVL<string, string>();
        arbol.Insertar("P003", "Café");
        arbol.Insertar("P001", "Arroz");
        arbol.Insertar("P002", "Frijoles");

        ParClaveValor<string, string>[] pares = arbol.RecorridoInOrden();

        Assert.Equal(3, pares.Length);
        Assert.Equal("P001", pares[0].Clave);
        Assert.Equal("Arroz", pares[0].Valor);
        Assert.Equal("P002", pares[1].Clave);
        Assert.Equal("P003", pares[2].Clave);
        Assert.Equal(new[] { "Arroz", "Frijoles", "Café" }, arbol.ValoresInOrden());
    }

    // ---------------- Eliminación ----------------

    [Fact]
    public void Eliminar_Hoja_UnHijo_DosHijos()
    {
        var arbol = new ArbolAVL<int, int>();
        foreach (int clave in new[] { 50, 30, 70, 20, 40, 60, 80, 10 })
        {
            arbol.Insertar(clave, clave);
        }

        Assert.True(arbol.Eliminar(10)); // Hoja.
        Assert.True(arbol.VerificarInvariantes());
        Assert.True(arbol.Eliminar(20)); // También hoja (su único hijo, 10, ya se eliminó).
        arbol.Insertar(65, 65);
        Assert.True(arbol.Eliminar(60)); // Un hijo (65).
        Assert.True(arbol.VerificarInvariantes());
        Assert.True(arbol.Eliminar(50)); // Raíz con dos hijos.
        Assert.True(arbol.VerificarInvariantes());

        Assert.Equal(new[] { 30, 40, 65, 70, 80 }, arbol.ClavesInOrden());
        Assert.Equal(5, arbol.Conteo);
    }

    [Fact]
    public void Eliminar_ClaveInexistente_DevuelveFalseSinCambios()
    {
        var arbol = new ArbolAVL<int, int>();
        arbol.Insertar(1, 1);
        arbol.Insertar(2, 2);

        Assert.False(arbol.Eliminar(3));
        Assert.Equal(2, arbol.Conteo);
        Assert.True(arbol.VerificarInvariantes());
    }

    [Fact]
    public void Eliminar_UnicoElemento_DejaArbolVacioYReutilizable()
    {
        var arbol = new ArbolAVL<int, int>();
        arbol.Insertar(1, 1);

        Assert.True(arbol.Eliminar(1));
        Assert.True(arbol.EstaVacio);
        Assert.Equal(0, arbol.Altura);

        arbol.Insertar(2, 2);
        Assert.Equal(2, arbol.Buscar(2));
    }

    [Fact]
    public void Eliminar_ProvocaRotacionYMantieneBalance()
    {
        // Eliminar 1 desbalancea la raíz hacia la derecha y fuerza una rotación.
        var arbol = new ArbolAVL<int, int>();
        foreach (int clave in new[] { 2, 1, 3, 4 })
        {
            arbol.Insertar(clave, clave);
        }

        arbol.Eliminar(1);

        Assert.True(arbol.VerificarInvariantes());
        Assert.Equal(2, arbol.Altura);
        Assert.Equal(new[] { 2, 3, 4 }, arbol.ClavesInOrden());
    }

    [Fact]
    public void Limpiar_VaciaElArbol()
    {
        var arbol = new ArbolAVL<int, int>();
        arbol.Insertar(1, 1);
        arbol.Insertar(2, 2);
        arbol.Limpiar();

        Assert.True(arbol.EstaVacio);
        Assert.Equal(0, arbol.Altura);
        Assert.False(arbol.ContieneClave(1));
    }

    // ---------------- Balance con muchas inserciones ----------------

    [Fact]
    public void InsercionesAscendentes_ProducenArbolPerfectamenteBalanceado()
    {
        // Peor caso de un ABB no balanceado (degeneraría en lista con altura 1023).
        const int cantidad = 1023; // 2^10 - 1
        var arbol = new ArbolAVL<int, int>();
        for (int i = 1; i <= cantidad; i++)
        {
            arbol.Insertar(i, i);
        }

        Assert.Equal(cantidad, arbol.Conteo);
        Assert.Equal(10, arbol.Altura);
        Assert.True(arbol.VerificarInvariantes());
    }

    [Fact]
    public void InsercionesDescendentes_AlturaLogaritmica()
    {
        const int cantidad = 10_000;
        var arbol = new ArbolAVL<int, int>();
        for (int i = cantidad; i >= 1; i--)
        {
            arbol.Insertar(i, i);
        }

        Assert.True(arbol.VerificarInvariantes());
        Assert.True(arbol.Altura <= AlturaMaximaAVL(cantidad),
            $"Altura {arbol.Altura} supera la cota AVL {AlturaMaximaAVL(cantidad):F2}");
    }

    [Fact]
    public void ClavesTexto_EstiloCodigoProducto_SeOrdenanYBalancean()
    {
        var arbol = new ArbolAVL<string, int>();
        for (int i = 1; i <= 2000; i++)
        {
            arbol.Insertar($"P{i:D5}", i);
        }

        Assert.True(arbol.VerificarInvariantes());
        Assert.True(arbol.Altura <= AlturaMaximaAVL(2000));
        string[] claves = arbol.ClavesInOrden();
        Assert.Equal("P00001", claves[0]);
        Assert.Equal("P02000", claves[^1]);
        Assert.Equal(1500, arbol.Buscar("P01500"));
    }

    [Fact]
    public void OperacionesAleatorias_ContrastadasConModeloDeReferencia()
    {
        // Modelo de referencia: arreglo booleano indexado por clave (solo arreglos nativos).
        const int rangoClaves = 2000;
        const int operaciones = 20_000;
        var aleatorio = new Random(12345);
        var presente = new bool[rangoClaves];
        var valores = new int[rangoClaves];
        int conteoEsperado = 0;
        var arbol = new ArbolAVL<int, int>();

        for (int paso = 0; paso < operaciones; paso++)
        {
            int clave = aleatorio.Next(rangoClaves);
            int operacion = aleatorio.Next(3);

            if (operacion == 0)
            {
                bool insertado = arbol.IntentarInsertar(clave, paso);
                Assert.Equal(!presente[clave], insertado);
                if (insertado)
                {
                    presente[clave] = true;
                    valores[clave] = paso;
                    conteoEsperado++;
                }
            }
            else if (operacion == 1)
            {
                bool eliminado = arbol.Eliminar(clave);
                Assert.Equal(presente[clave], eliminado);
                if (eliminado)
                {
                    presente[clave] = false;
                    conteoEsperado--;
                }
            }
            else
            {
                Assert.Equal(presente[clave], arbol.IntentarBuscar(clave, out int valor));
                if (presente[clave])
                {
                    Assert.Equal(valores[clave], valor);
                }
            }

            if (paso % 1000 == 0)
            {
                Assert.True(arbol.VerificarInvariantes(), $"Invariantes rotas en el paso {paso}");
            }
        }

        Assert.Equal(conteoEsperado, arbol.Conteo);
        Assert.True(arbol.VerificarInvariantes());
        Assert.True(arbol.Altura <= AlturaMaximaAVL(arbol.Conteo));

        // El recorrido in-orden debe coincidir exactamente con las claves presentes del modelo.
        int[] claves = arbol.ClavesInOrden();
        int indice = 0;
        for (int clave = 0; clave < rangoClaves; clave++)
        {
            if (presente[clave])
            {
                Assert.Equal(clave, claves[indice++]);
            }
        }
        Assert.Equal(claves.Length, indice);
    }

    [Fact]
    public void EliminarTodoEnOrdenAleatorio_MantieneInvariantesHastaVaciar()
    {
        const int cantidad = 3000;
        var arbol = new ArbolAVL<int, int>();
        var claves = new int[cantidad];
        for (int i = 0; i < cantidad; i++)
        {
            claves[i] = i;
            arbol.Insertar(i, i);
        }

        // Barajado Fisher-Yates propio.
        var aleatorio = new Random(7);
        for (int i = cantidad - 1; i > 0; i--)
        {
            int j = aleatorio.Next(i + 1);
            (claves[i], claves[j]) = (claves[j], claves[i]);
        }

        for (int i = 0; i < cantidad; i++)
        {
            Assert.True(arbol.Eliminar(claves[i]));
            if (i % 250 == 0)
            {
                Assert.True(arbol.VerificarInvariantes());
            }
        }

        Assert.True(arbol.EstaVacio);
        Assert.Equal(0, arbol.Altura);
    }
}

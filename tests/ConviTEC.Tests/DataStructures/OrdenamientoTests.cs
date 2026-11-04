using System;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Ordenamiento;

namespace ConviTEC.Tests.DataStructures;

/// <summary>
/// Pruebas comunes a ambos algoritmos (parametrizadas por nombre) y pruebas específicas de estabilidad.
/// </summary>
public class OrdenamientoTests
{
    public const string Merge = "MergeSort";
    public const string Quick = "QuickSort";

    private static void Ordenar<T>(string algoritmo, T[] arreglo, Comparacion<T> comparar)
    {
        if (algoritmo == Merge)
        {
            MergeSort.Ordenar(arreglo, comparar);
        }
        else
        {
            QuickSort.Ordenar(arreglo, comparar);
        }
    }

    private static int[] Aleatorio(int cantidad, int maximo, int semilla)
    {
        var aleatorio = new Random(semilla);
        var arreglo = new int[cantidad];
        for (int i = 0; i < cantidad; i++)
        {
            arreglo[i] = aleatorio.Next(maximo);
        }
        return arreglo;
    }

    /// <summary>Verifica orden no decreciente y que sea una permutación del original (conteo por valor).</summary>
    private static void AfirmarOrdenadoYPermutacion(int[] original, int[] ordenado, int maximo)
    {
        Assert.Equal(original.Length, ordenado.Length);
        for (int i = 1; i < ordenado.Length; i++)
        {
            Assert.True(ordenado[i - 1] <= ordenado[i], $"Desorden en la posición {i}");
        }

        var apariciones = new int[maximo];
        foreach (int valor in original)
        {
            apariciones[valor]++;
        }
        foreach (int valor in ordenado)
        {
            apariciones[valor]--;
        }
        foreach (int diferencia in apariciones)
        {
            Assert.Equal(0, diferencia);
        }
    }

    private static int[] Copiar(int[] arreglo)
    {
        var copia = new int[arreglo.Length];
        for (int i = 0; i < arreglo.Length; i++)
        {
            copia[i] = arreglo[i];
        }
        return copia;
    }

    // ---------------- Casos especiales ----------------

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void ArregloNulo_LanzaArgumentNull(string algoritmo)
    {
        Assert.Throws<ArgumentNullException>(() => Ordenar<int>(algoritmo, null!, (a, b) => a - b));
    }

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void ComparacionNula_LanzaArgumentNull(string algoritmo)
    {
        Assert.Throws<ArgumentNullException>(() => Ordenar(algoritmo, new[] { 2, 1 }, null!));
    }

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void ArregloVacioYUnElemento_NoFallan(string algoritmo)
    {
        var vacio = Array.Empty<int>();
        var uno = new[] { 42 };

        Ordenar(algoritmo, vacio, Comparadores.Ascendente<int>());
        Ordenar(algoritmo, uno, Comparadores.Ascendente<int>());

        Assert.Empty(vacio);
        Assert.Equal(new[] { 42 }, uno);
    }

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void CasosClasicos(string algoritmo)
    {
        var ascendente = new[] { 1, 2, 3, 4, 5 };
        var descendente = new[] { 5, 4, 3, 2, 1 };
        var iguales = new[] { 7, 7, 7, 7 };
        var conDuplicados = new[] { 3, 1, 3, 2, 1, 3 };
        var conNegativos = new[] { 0, -5, 10, -1, 3 };

        Ordenar(algoritmo, ascendente, Comparadores.Ascendente<int>());
        Ordenar(algoritmo, descendente, Comparadores.Ascendente<int>());
        Ordenar(algoritmo, iguales, Comparadores.Ascendente<int>());
        Ordenar(algoritmo, conDuplicados, Comparadores.Ascendente<int>());
        Ordenar(algoritmo, conNegativos, Comparadores.Ascendente<int>());

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, ascendente);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, descendente);
        Assert.Equal(new[] { 7, 7, 7, 7 }, iguales);
        Assert.Equal(new[] { 1, 1, 2, 3, 3, 3 }, conDuplicados);
        Assert.Equal(new[] { -5, -1, 0, 3, 10 }, conNegativos);
    }

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void OrdenDescendente_ConComparadorInvertido(string algoritmo)
    {
        var arreglo = new[] { 3, 9, 1, 5 };

        Ordenar(algoritmo, arreglo, Comparadores.Descendente<int>());

        Assert.Equal(new[] { 9, 5, 3, 1 }, arreglo);
    }

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void TextosConNulos_NulosAlInicio(string algoritmo)
    {
        var arreglo = new[] { "cafe", null, "arroz", "leche", null };

        Ordenar(algoritmo, arreglo, Comparadores.Ascendente<string?>());

        Assert.Equal(new[] { null, null, "arroz", "cafe", "leche" }, arreglo);
    }

    // ---------------- Volumen ----------------

    [Theory]
    [InlineData(Merge, 10_000, 1_000)]
    [InlineData(Quick, 10_000, 1_000)]
    [InlineData(Merge, 50_000, 10)]   // Muchísimos duplicados.
    [InlineData(Quick, 50_000, 10)]
    [InlineData(Merge, 1_001, 50_000)]
    [InlineData(Quick, 1_001, 50_000)]
    public void ArreglosAleatorios_QuedanOrdenados(string algoritmo, int cantidad, int maximo)
    {
        int[] original = Aleatorio(cantidad, maximo, semilla: cantidad + maximo);
        int[] arreglo = Copiar(original);

        Ordenar(algoritmo, arreglo, Comparadores.Ascendente<int>());

        AfirmarOrdenadoYPermutacion(original, arreglo, maximo);
    }

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void TodosIguales_GranVolumen_NoDesbordaLaPila(string algoritmo)
    {
        var arreglo = new int[200_000];
        for (int i = 0; i < arreglo.Length; i++)
        {
            arreglo[i] = 5;
        }

        Ordenar(algoritmo, arreglo, Comparadores.Ascendente<int>());

        Assert.Equal(5, arreglo[0]);
        Assert.Equal(5, arreglo[^1]);
    }

    [Theory]
    [InlineData(Merge)]
    [InlineData(Quick)]
    public void YaOrdenadoYInverso_GranVolumen(string algoritmo)
    {
        const int cantidad = 100_000;
        var ordenado = new int[cantidad];
        var inverso = new int[cantidad];
        for (int i = 0; i < cantidad; i++)
        {
            ordenado[i] = i;
            inverso[i] = cantidad - 1 - i;
        }

        Ordenar(algoritmo, ordenado, Comparadores.Ascendente<int>());
        Ordenar(algoritmo, inverso, Comparadores.Ascendente<int>());

        for (int i = 0; i < cantidad; i++)
        {
            Assert.Equal(i, ordenado[i]);
            Assert.Equal(i, inverso[i]);
        }
    }

    // ---------------- Estabilidad y comparadores compuestos ----------------

    private sealed record ProductoPrueba(string Nombre, int Precio, int OrdenOriginal);

    [Fact]
    public void MergeSort_EsEstable()
    {
        var aleatorio = new Random(99);
        var productos = new ProductoPrueba[5000];
        for (int i = 0; i < productos.Length; i++)
        {
            productos[i] = new ProductoPrueba($"P{i}", aleatorio.Next(20), i); // Pocos precios -> muchos empates.
        }

        MergeSort.Ordenar(productos, Comparadores.PorClave<ProductoPrueba, int>(p => p.Precio));

        for (int i = 1; i < productos.Length; i++)
        {
            Assert.True(productos[i - 1].Precio <= productos[i].Precio);
            if (productos[i - 1].Precio == productos[i].Precio)
            {
                Assert.True(productos[i - 1].OrdenOriginal < productos[i].OrdenOriginal,
                    "MergeSort alteró el orden relativo de elementos equivalentes");
            }
        }
    }

    [Fact]
    public void Comparadores_LuegoEncadenaCriterios()
    {
        var productos = new[]
        {
            new ProductoPrueba("Cafe", 3200, 0),
            new ProductoPrueba("Arroz", 1350, 1),
            new ProductoPrueba("Azucar", 1350, 2),
            new ProductoPrueba("Aceite", 3200, 3),
        };

        // Precio descendente y, a igual precio, nombre ascendente.
        Comparacion<ProductoPrueba> criterio = Comparadores.Luego(
            Comparadores.Invertir(Comparadores.PorClave<ProductoPrueba, int>(p => p.Precio)),
            Comparadores.PorClave<ProductoPrueba, string>(p => p.Nombre));

        QuickSort.Ordenar(productos, criterio);

        Assert.Equal("Aceite", productos[0].Nombre);
        Assert.Equal("Cafe", productos[1].Nombre);
        Assert.Equal("Arroz", productos[2].Nombre);
        Assert.Equal("Azucar", productos[3].Nombre);
    }

    [Fact]
    public void SobrecargaOrdenNatural_Funciona()
    {
        var a = new[] { "c", "a", "b" };
        var b = new[] { 3, 1, 2 };

        MergeSort.Ordenar(a);
        QuickSort.Ordenar(b);

        Assert.Equal(new[] { "a", "b", "c" }, a);
        Assert.Equal(new[] { 1, 2, 3 }, b);
    }

    [Fact]
    public void Comparadores_ArgumentosNulos_Lanzan()
    {
        Assert.Throws<ArgumentNullException>(() => Comparadores.Invertir<int>(null!));
        Assert.Throws<ArgumentNullException>(() => Comparadores.PorClave<int, int>(null!));
        Assert.Throws<ArgumentNullException>(() => Comparadores.Luego<int>(null!, (x, y) => 0));
    }
}

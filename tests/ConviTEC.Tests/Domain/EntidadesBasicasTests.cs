using System;
using ConviTEC.DataStructures.Comun;
using ConviTEC.Domain.Catalogo;
using ConviTEC.Domain.Inventarios;
using ConviTEC.Domain.Sedes;

namespace ConviTEC.Tests.Domain;

public class ProductoTests
{
    [Fact]
    public void ConstructorValido_NormalizaCodigoYRecortaTextos()
    {
        var producto = new Producto("  p001 ", " Arroz 1 kg ", null, " Granos ", 1350m);

        Assert.Equal("P001", producto.Codigo);
        Assert.Equal("Arroz 1 kg", producto.Nombre);
        Assert.Equal(string.Empty, producto.Descripcion);
        Assert.Equal("Granos", producto.Categoria);
        Assert.Equal(1350m, producto.Precio);
    }

    [Fact]
    public void PrecioCero_EsValido()
    {
        Assert.Equal(0m, new Producto("P1", "Muestra gratis", "", "Promo", 0m).Precio);
    }

    [Theory]
    [InlineData(null, "Nombre", "Cat", 10)]
    [InlineData("  ", "Nombre", "Cat", 10)]
    [InlineData("P1", "", "Cat", 10)]
    [InlineData("P1", "Nombre", " ", 10)]
    public void TextosObligatoriosVacios_Lanzan(string? codigo, string nombre, string categoria, int precio)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Producto(codigo!, nombre, null, categoria, precio));
    }

    [Fact]
    public void PrecioNegativo_Lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Producto("P1", "X", null, "C", -1m));
    }

    [Fact]
    public void Igualdad_PorCodigo()
    {
        var a = new Producto("P001", "Arroz", null, "Granos", 1000m);
        var b = new Producto("p001", "Otro nombre", null, "Otra", 5m);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, new Producto("P002", "Arroz", null, "Granos", 1000m));
    }
}

public class SedeTests
{
    [Fact]
    public void ConstructorValido()
    {
        var sede = new Sede("sjo", "San José", "San José");

        Assert.Equal("SJO", sede.Codigo);
        Assert.Equal("San José", sede.UbicacionNodo);
    }

    [Theory]
    [InlineData("", "San José", "SJ")]
    [InlineData("SJO", "", "SJ")]
    [InlineData("SJO", "San José", " ")]
    public void DatosVacios_Lanzan(string codigo, string nombre, string nodo)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Sede(codigo, nombre, nodo));
    }

    [Fact]
    public void UbicacionYCoordenadas_SonOpcionales()
    {
        var sinDatos = new Sede("SJO", "San José", "San José");
        var conDatos = new Sede("SJO", "San José", "San José", "  San José, San José ", 9.9281, -84.0907);

        Assert.Null(sinDatos.Ubicacion);
        Assert.Null(sinDatos.Latitud);
        Assert.Null(sinDatos.Longitud);
        Assert.Equal("San José, San José", conDatos.Ubicacion);
        Assert.Equal(9.9281, conDatos.Latitud);
        Assert.Equal(-84.0907, conDatos.Longitud);
        Assert.Null(new Sede("SJO", "San José", "San José", "   ").Ubicacion);   // Texto vacío = sin ubicación.
    }

    [Theory]
    [InlineData(91.0, 0.0)]
    [InlineData(-90.5, 0.0)]
    [InlineData(0.0, 180.1)]
    [InlineData(0.0, -181.0)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(0.0, double.PositiveInfinity)]
    public void CoordenadasFueraDeRango_Lanzan(double latitud, double longitud)
    {
        Assert.Throws<ArgumentException>(() => new Sede("SJO", "San José", "San José", null, latitud, longitud));
        Assert.NotNull(Sede.ValidarCoordenadas(latitud, longitud));
    }

    [Fact]
    public void UnaSolaCoordenada_LanzaPeroLosExtremosValidosPasan()
    {
        Assert.Throws<ArgumentException>(() => new Sede("SJO", "San José", "San José", null, 9.9, null));
        Assert.Throws<ArgumentException>(() => new Sede("SJO", "San José", "San José", null, null, -84.0));
        Assert.Null(Sede.ValidarCoordenadas(null, null));
        Assert.Null(Sede.ValidarCoordenadas(90, 180));
        Assert.Null(Sede.ValidarCoordenadas(-90, -180));
    }
}

public class ItemInventarioTests
{
    private static readonly Producto Arroz = new("P001", "Arroz", null, "Granos", 1350m);

    [Fact]
    public void Nuevo_DisponibleIgualACantidad()
    {
        var item = new ItemInventario(Arroz, 10);

        Assert.Equal(10, item.Cantidad);
        Assert.Equal(0, item.CantidadReservada);
        Assert.Equal(10, item.Disponible);
        Assert.Equal("P001", item.CodigoProducto);
    }

    [Fact]
    public void CantidadCero_EsValida()
    {
        Assert.Equal(0, new ItemInventario(Arroz, 0).Disponible);
    }

    [Fact]
    public void ConstructorInvalido_Lanza()
    {
        Assert.Throws<ArgumentNullException>(() => new ItemInventario(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ItemInventario(Arroz, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ItemInventario(Arroz, 5, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ItemInventario(Arroz, 5, 6));
    }

    [Fact]
    public void Reservar_ReduceDisponibleSinCambiarCantidad()
    {
        var item = new ItemInventario(Arroz, 10);
        item.Reservar(4);

        Assert.Equal(10, item.Cantidad);
        Assert.Equal(4, item.CantidadReservada);
        Assert.Equal(6, item.Disponible);
    }

    [Fact]
    public void Reservar_MasQueDisponible_LanzaStockInsuficiente()
    {
        var item = new ItemInventario(Arroz, 10, 8);

        var excepcion = Assert.Throws<StockInsuficienteException>(() => item.Reservar(3));
        Assert.Equal("P001", excepcion.CodigoProducto);
        Assert.Equal(3, excepcion.CantidadSolicitada);
        Assert.Equal(2, excepcion.CantidadDisponible);
        Assert.Equal(8, item.CantidadReservada); // Sin cambios.
    }

    [Fact]
    public void Reservar_ExactamenteLoDisponible_Funciona()
    {
        var item = new ItemInventario(Arroz, 5);
        item.Reservar(5);

        Assert.Equal(0, item.Disponible);
        Assert.Throws<StockInsuficienteException>(() => item.Reservar(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void UnidadesNoPositivas_Lanzan(int unidades)
    {
        var item = new ItemInventario(Arroz, 10, 5);

        Assert.Throws<ArgumentOutOfRangeException>(() => item.Reservar(unidades));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.LiberarReserva(unidades));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.ConfirmarSalida(unidades));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.AgregarExistencias(unidades));
    }

    [Fact]
    public void LiberarReserva_DevuelveADisponible()
    {
        var item = new ItemInventario(Arroz, 10, 6);
        item.LiberarReserva(4);

        Assert.Equal(2, item.CantidadReservada);
        Assert.Equal(8, item.Disponible);
        Assert.Throws<InvalidOperationException>(() => item.LiberarReserva(3));
    }

    [Fact]
    public void ConfirmarSalida_DescuentaCantidadYReserva()
    {
        var item = new ItemInventario(Arroz, 10, 6);
        item.ConfirmarSalida(6);

        Assert.Equal(4, item.Cantidad);
        Assert.Equal(0, item.CantidadReservada);
        Assert.Equal(4, item.Disponible);
        Assert.Throws<InvalidOperationException>(() => item.ConfirmarSalida(1));
    }

    [Fact]
    public void AgregarExistencias_AumentaCantidad()
    {
        var item = new ItemInventario(Arroz, 0);
        item.AgregarExistencias(12);

        Assert.Equal(12, item.Disponible);
    }
}

public class InventarioRemotoTests
{
    private static readonly Producto Arroz = new("P001", "Arroz", null, "Granos", 1350m);
    private static readonly Producto Cafe = new("P003", "Café", null, "Abarrotes", 3200m);

    [Fact]
    public void ConsultaDisponibilidad_InexistenteDevuelveCero()
    {
        var inventario = new InventarioRemoto("lim", new DateTime(2026, 11, 7),
            new[] { new ExistenciaRemota(Cafe, 4), new ExistenciaRemota(Arroz, 9) });

        Assert.Equal("LIM", inventario.CodigoSede);
        Assert.Equal(2, inventario.CantidadProductos);
        Assert.Equal(9, inventario.DisponibleDe("p001"));
        Assert.Equal(0, inventario.DisponibleDe("P999"));
        Assert.False(inventario.IntentarObtenerExistencia("P999", out _));
        ExistenciaRemota[] ordenadas = inventario.ObtenerExistencias();
        Assert.Equal("P001", ordenadas[0].CodigoProducto); // Ordenadas por código.
    }

    [Fact]
    public void SinExistencias_EsValido()
    {
        var inventario = new InventarioRemoto("ALA", DateTime.Now, Array.Empty<ExistenciaRemota>());

        Assert.Equal(0, inventario.CantidadProductos);
    }

    [Fact]
    public void ProductoDuplicado_Lanza()
    {
        Assert.Throws<ClaveDuplicadaException>(() => new InventarioRemoto("LIM", DateTime.Now,
            new[] { new ExistenciaRemota(Arroz, 1), new ExistenciaRemota(Arroz, 2) }));
    }

    [Fact]
    public void DatosInvalidos_Lanzan()
    {
        Assert.ThrowsAny<ArgumentException>(() => new InventarioRemoto("", DateTime.Now, Array.Empty<ExistenciaRemota>()));
        Assert.Throws<ArgumentNullException>(() => new InventarioRemoto("LIM", DateTime.Now, null!));
        Assert.Throws<ArgumentException>(() => new InventarioRemoto("LIM", DateTime.Now, new ExistenciaRemota[] { null! }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExistenciaRemota(Arroz, -1));
    }
}

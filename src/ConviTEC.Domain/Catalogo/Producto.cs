using System;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Catalogo;

/// <summary>
/// Producto del catálogo. Inmutable. El <see cref="Codigo"/> es único y se normaliza a mayúsculas.
/// Dos productos son iguales si tienen el mismo código.
/// </summary>
public sealed class Producto : IEquatable<Producto>
{
    public Producto(string codigo, string nombre, string? descripcion, string categoria, decimal precio)
    {
        Codigo = Validacion.Codigo(codigo, nameof(codigo), "Código del producto");
        Nombre = Validacion.TextoRequerido(nombre, nameof(nombre), "Nombre del producto");
        Descripcion = Validacion.TextoOpcional(descripcion);
        Categoria = Validacion.TextoRequerido(categoria, nameof(categoria), "Categoría del producto");
        Precio = Validacion.MontoNoNegativo(precio, nameof(precio), "Precio del producto");
    }

    public string Codigo { get; }

    public string Nombre { get; }

    public string Descripcion { get; }

    public string Categoria { get; }

    /// <summary>Precio unitario en colones (≥ 0).</summary>
    public decimal Precio { get; }

    public bool Equals(Producto? otro) => otro is not null && string.Equals(Codigo, otro.Codigo, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as Producto);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Codigo);

    public override string ToString() => $"{Codigo} - {Nombre}";
}

using System;
using System.Diagnostics.CodeAnalysis;
using ConviTEC.DataStructures.Arboles;
using ConviTEC.Domain.Comun;

namespace ConviTEC.Domain.Inventarios;

/// <summary>
/// Instantánea del inventario de otra sede (lo que la sede local sabe de ella).
/// Inmutable: cada reporte nuevo reemplaza la instantánea completa.
/// Las existencias se indexan por código de producto en un <see cref="ArbolAVL{TClave,TValor}"/>.
/// </summary>
public sealed class InventarioRemoto
{
    private readonly ArbolAVL<string, ExistenciaRemota> _existencias = new();

    /// <summary>
    /// Crea la instantánea. Lanza <c>ClaveDuplicadaException</c> si un producto aparece dos veces.
    /// Un arreglo vacío es válido (la sede no tiene productos).
    /// </summary>
    public InventarioRemoto(string codigoSede, DateTime fechaActualizacion, ExistenciaRemota[] existencias)
    {
        CodigoSede = Validacion.Codigo(codigoSede, nameof(codigoSede), "Código de la sede remota");
        FechaActualizacion = fechaActualizacion;
        Validacion.NoNulo(existencias, nameof(existencias), "Existencias de la sede remota");

        foreach (ExistenciaRemota existencia in existencias)
        {
            if (existencia is null)
            {
                throw new ArgumentException("El inventario remoto contiene una existencia nula.", nameof(existencias));
            }
            _existencias.Insertar(existencia.CodigoProducto, existencia);
        }
    }

    public string CodigoSede { get; }

    /// <summary>Momento en que la sede remota generó el reporte.</summary>
    public DateTime FechaActualizacion { get; }

    public int CantidadProductos => _existencias.Conteo;

    /// <summary>Unidades disponibles del producto en la sede remota; 0 si no lo tiene.</summary>
    public int DisponibleDe(string codigoProducto)
    {
        return IntentarObtenerExistencia(codigoProducto, out ExistenciaRemota? existencia)
            ? existencia.CantidadDisponible
            : 0;
    }

    public bool IntentarObtenerExistencia(string codigoProducto, [MaybeNullWhen(false)] out ExistenciaRemota existencia)
    {
        string codigo = Validacion.Codigo(codigoProducto, nameof(codigoProducto), "Código del producto");
        return _existencias.IntentarBuscar(codigo, out existencia);
    }

    /// <summary>Existencias ordenadas por código de producto.</summary>
    public ExistenciaRemota[] ObtenerExistencias() => _existencias.ValoresInOrden();
}

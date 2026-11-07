namespace ConviTEC.DataStructures.Comun;

/// <summary>
/// Delegado propio de comparación (reemplaza a System.Comparison / IComparer de librería).
/// Debe devolver un número negativo si <paramref name="x"/> va antes que <paramref name="y"/>,
/// cero si son equivalentes y positivo si <paramref name="x"/> va después.
/// </summary>
public delegate int Comparacion<in T>(T x, T y);

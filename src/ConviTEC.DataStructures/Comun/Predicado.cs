namespace ConviTEC.DataStructures.Comun;

/// <summary>
/// Delegado propio que indica si un elemento cumple una condición (usado en búsquedas y filtros).
/// </summary>
public delegate bool Predicado<in T>(T elemento);

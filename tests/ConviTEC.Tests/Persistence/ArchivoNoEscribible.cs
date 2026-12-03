using System;
using System.IO;

namespace ConviTEC.Tests.Persistence;

/// <summary>
/// Hace que un archivo JSON no se pueda guardar, igual en Windows y en Linux: aparta el archivo y pone en su lugar una
/// carpeta con el mismo nombre (con algo dentro), de modo que el "renombrar el temporal sobre el archivo" de la escritura
/// atómica falle con un error de entrada/salida. Al liberarla, deja el archivo original como estaba.
/// (Un bloqueo con FileShare.None solo es obligatorio en Windows; así las pruebas de fallo de escritura corren en cualquier SO.)
/// </summary>
internal sealed class ArchivoNoEscribible : IDisposable
{
    private readonly string _ruta;
    private readonly string _respaldo;

    public ArchivoNoEscribible(string ruta)
    {
        _ruta = ruta;
        _respaldo = ruta + ".respaldo-prueba";
        File.Move(ruta, _respaldo);
        Directory.CreateDirectory(ruta);
        File.WriteAllText(Path.Combine(ruta, "marca.txt"), "bloqueo de prueba");
    }

    public void Dispose()
    {
        Directory.Delete(_ruta, recursive: true);
        File.Move(_respaldo, _ruta);
    }
}

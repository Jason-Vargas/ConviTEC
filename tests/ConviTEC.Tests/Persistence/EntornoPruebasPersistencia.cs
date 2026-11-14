using System;
using System.IO;
using System.Text;
using ConviTEC.Persistence;

namespace ConviTEC.Tests.Persistence;

/// <summary>
/// Carpeta temporal aislada por prueba, con una semilla pequeña y conocida:
/// catálogo P001–P004; inventario semilla para SJO (P001=10, P002=5, P003=0) y LIM (P004=7).
/// Se elimina al terminar la prueba.
/// </summary>
internal sealed class EntornoPruebasPersistencia : IDisposable
{
    public const string CatalogoSemilla = """
        {
          "productos": [
            { "codigo": "P001", "nombre": "Arroz 1 kg", "descripcion": "Grano entero", "categoria": "Granos", "precio": 1350 },
            { "codigo": "P002", "nombre": "Frijoles", "descripcion": "", "categoria": "Granos", "precio": 1600.50 },
            { "codigo": "P003", "nombre": "Café", "descripcion": "Tueste oscuro", "categoria": "Abarrotes", "precio": 3200 },
            { "codigo": "P004", "nombre": "Pan bon", "descripcion": "Solo en Limón", "categoria": "Panadería", "precio": 1800 }
          ]
        }
        """;

    public EntornoPruebasPersistencia()
    {
        Raiz = Path.Combine(Path.GetTempPath(), "convitec-pruebas", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(Raiz, "seed", "inventarios"));

        EscribirSemilla("catalogo.json", CatalogoSemilla);
        EscribirSemilla(Path.Combine("inventarios", "inventario-SJO.json"), """
            { "sede": "SJO", "existencias": [
                { "codigoProducto": "P001", "cantidad": 10 },
                { "codigoProducto": "P002", "cantidad": 5 },
                { "codigoProducto": "P003", "cantidad": 0 } ] }
            """);
        EscribirSemilla(Path.Combine("inventarios", "inventario-LIM.json"), """
            { "sede": "LIM", "existencias": [ { "codigoProducto": "P004", "cantidad": 7 } ] }
            """);
    }

    public string Raiz { get; }

    public string DirectorioSemilla => Path.Combine(Raiz, "seed");

    public RepositorioSedeJson CrearRepositorio(string sede = "SJO") => new(sede, Raiz);

    public string RutaArchivo(string sede, string nombreArchivo) => Path.Combine(Raiz, sede, nombreArchivo);

    public void EscribirArchivoDeSede(string sede, string nombreArchivo, string contenido)
    {
        Directory.CreateDirectory(Path.Combine(Raiz, sede));
        File.WriteAllText(RutaArchivo(sede, nombreArchivo), contenido, Encoding.UTF8);
    }

    public void EscribirSemilla(string rutaRelativa, string contenido)
    {
        File.WriteAllText(Path.Combine(DirectorioSemilla, rutaRelativa), contenido, Encoding.UTF8);
    }

    /// <summary>Cantidad de archivos de la sede cuyo nombre contiene el texto indicado (p. ej. ".corrupto-").</summary>
    public int ContarArchivos(string sede, string fragmento)
    {
        int total = 0;
        foreach (string archivo in Directory.GetFiles(Path.Combine(Raiz, sede)))
        {
            if (Path.GetFileName(archivo).Contains(fragmento, StringComparison.Ordinal))
            {
                total++;
            }
        }
        return total;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Raiz, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }
}

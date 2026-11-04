# ConviTEC — Guía del proyecto

Proyecto universitario — TEC Costa Rica, curso **Algoritmos y Estructuras de Datos 1**.
Lenguaje: **C# / .NET 8**.

## Resumen

ConviTEC es una cadena de tiendas con varias **sedes** (actualmente Liberia, Alajuela, San José y Limón).
Las sedes **deben ser configurables** (pueden agregarse, quitarse o cambiar): nunca quemar sedes en el código;
se leen de `data/grafo.json` y de la configuración.

- Cada sede es una **instancia independiente de la MISMA aplicación** (`ConviTEC.Web`): backend ASP.NET Core
  minimal API + frontend web estático (`wwwroot`) servido por el mismo backend.
- Cada sede tiene **sus propios archivos JSON locales** (no comparte almacenamiento con otras sedes).
- Las sedes se comunican **SOLO por RabbitMQ**. Nunca por HTTP entre sedes, archivos compartidos ni BD.
- Deben poder correr en **computadoras distintas** (host de RabbitMQ, puertos y rutas de datos configurables).
- Las sedes forman un **grafo** (rutas con distancias); se usa **Dijkstra propio** para rutas más cortas.

## REGLAS OBLIGATORIAS (críticas — aplicar en TODO el proyecto, incluidos los tests)

1. **PROHIBIDO usar colecciones nativas**: `List<T>`, `Dictionary`, `HashSet`, `Queue`, `Stack`, `LinkedList`,
   `SortedX` (`SortedList`, `SortedSet`, `SortedDictionary`), `PriorityQueue`, `ConcurrentX`, `ArrayList`,
   `Hashtable`, colecciones inmutables/`ObjectModel`, `IEnumerable` de LINQ, etc.
   **Solo se permiten arreglos nativos `T[]`** como base de las estructuras propias (en `ConviTEC.DataStructures`).
2. **PROHIBIDO usar `Sort()`, `OrderBy()`, `Array.Sort`, LINQ** o cualquier ordenamiento/búsqueda de librería
   (`Array.BinarySearch`, `Array.IndexOf`, `Array.Find*`, `Span.Sort`, etc.). **Todo algoritmo lo implementamos nosotros.**
3. **PROHIBIDO usar bases de datos.** Persistencia en **archivos JSON locales por sede**.
4. **Programación orientada a objetos** y **separación clara de capas**:
   Estructuras de datos / Dominio / Lógica de negocio (servicios) / Persistencia / Mensajería / API / Frontend.
5. **Manejar casos especiales**: colecciones vacías, elementos inexistentes, duplicados, destinos inalcanzables,
   entradas inválidas, errores de comunicación (RabbitMQ caído, mensajes mal formados, timeouts).
6. **Nombres descriptivos** y **código comentado en español** donde aporte.

### Cómo se hacen cumplir las reglas 1 y 2

- `Directory.Build.props` desactiva `ImplicitUsings` (para que `System.Linq` y `System.Collections.Generic`
  no se importen solos) y agrega `Microsoft.CodeAnalysis.BannedApiAnalyzers` a todos los proyectos.
- `BannedSymbols.txt` lista los tipos y métodos prohibidos. Usarlos produce el **error de compilación `RS0030`**.
- **Nunca** eliminar entradas de `BannedSymbols.txt`, suprimir `RS0030` (`#pragma`, `NoWarn`, `SuppressMessage`)
  ni reactivar `ImplicitUsings` para "hacer compilar". Si falta algún símbolo prohibido, **agregarlo**.
- El analizador no detecta todo (p. ej. el nombre de un tipo nativo dentro de un string o reflexión):
  la regla aplica igual aunque compile.

### Aclaraciones prácticas

- Permitido: `T[]`, `string`, tipos primitivos, `System.Text.Json` (serializando DTOs con **arreglos `T[]`**),
  `IComparer<T>`/`IEquatable<T>`/`IComparable<T>` como contratos, ASP.NET Core y `RabbitMQ.Client`
  (aunque internamente usen colecciones, nuestro código no las manipula).
- Las estructuras propias pueden implementar `IEnumerable<T>` manualmente (con `yield`) solo para usar
  `foreach` (p. ej. `ListaEnlazada<T>`). LINQ sigue prohibido y el analizador lo bloquea.
- Los DTOs de persistencia/API usan `T[]`; la conversión a/desde estructuras propias es responsabilidad
  de la capa correspondiente.

## Estructura de la solución

```
ConviTEC.sln
global.json                 -> fija el SDK .NET 8
Directory.Build.props       -> net8.0, nullable, sin ImplicitUsings, analizador de APIs prohibidas
BannedSymbols.txt           -> APIs prohibidas (reglas 1 y 2)
docker-compose.yml          -> RabbitMQ para desarrollo (usuario convitec/convitec)
src/
  ConviTEC.DataStructures   -> estructuras propias (listas, pilas, colas, heap, tabla hash, grafo...). Sin dependencias.
  ConviTEC.Domain           -> entidades (Sede, Producto, Existencia, Ruta, ...). -> DataStructures
  ConviTEC.Core             -> servicios de negocio, grafo de sedes, Dijkstra, estadísticas.
                               Define las INTERFACES de persistencia y mensajería. -> DataStructures, Domain
  ConviTEC.Persistence      -> implementación JSON de los repositorios. -> DataStructures, Domain, Core
  ConviTEC.Messaging        -> implementación RabbitMQ (RabbitMQ.Client 7.x, API async). -> DataStructures, Domain, Core
  ConviTEC.Web              -> minimal API + wwwroot (frontend). Composición de dependencias. -> todos
tests/
  ConviTEC.Tests            -> xUnit
data/
  grafo.json                -> sedes + rutas (km) — fuente de las sedes configurables
  catalogo.json             -> productos
  inventarios/inventario-<CODIGO>.json -> inventario inicial por sede
```

Dirección de dependencias: `Web -> {Persistence, Messaging} -> Core -> Domain -> DataStructures`.
Core **no** depende de Persistence ni de Messaging (inversión de dependencias mediante interfaces).

## Estructuras disponibles (`ConviTEC.DataStructures`) — reutilizarlas, no duplicarlas

| Namespace | Tipo | Uso / notas |
|---|---|---|
| `Comun` | `Comparacion<T>`, `Predicado<T>` | Delegados propios (en vez de `Comparison`/`IComparer`/`Predicate`). |
| `Comun` | `Comparadores` | `Ascendente`, `Descendente`, `Invertir`, `PorClave`, `Luego` (criterios encadenados). |
| `Comun` | `EstructuraVaciaException`, `ElementoNoEncontradoException`, `ClaveDuplicadaException` | Excepciones con mensajes en español. |
| `Lineales` | `ListaEnlazada<T>` | Simple con cola; `IEnumerable<T>`, búsqueda por predicado, `ToArray()`. |
| `Lineales` | `Cola<T>`, `Pila<T>` | Enlazadas, O(1). Métodos `IntentarX` sin excepciones. |
| `Arboles` | `ArbolAVL<TClave,TValor>` | Claves únicas: `Insertar` rechaza duplicados, `Actualizar` exige existencia, `InsertarOActualizar` = upsert. |
| `Monticulos` | `MonticuloMinimo<T>` | Prioridad `double`; para Dijkstra con eliminación perezosa. |
| `Ordenamiento` | `MergeSort` (estable), `QuickSort` (no estable, 3 vías) | Sobre `T[]` con `Comparacion<T>`. |

Convención de errores: las operaciones que deben devolver un valor lanzan excepción si no pueden
(`Desencolar`, `Buscar`...) y existe siempre una variante `IntentarX(out ...)` que devuelve `bool`.
Índices inválidos → `ArgumentOutOfRangeException`; argumentos nulos → `ArgumentNullException`.

## Configuración por sede

Sección `ConviTEC` de `src/ConviTEC.Web/appsettings.json`, sobreescribible por variables de entorno
(`ConviTEC__SedeLocal=LIB`, `ConviTEC__RabbitMQ__Host=192.168.1.10`, ...) o argumentos de línea de comandos.

- `SedeLocal`: código de la sede que ejecuta esta instancia (debe existir en `grafo.json`).
- `DirectorioDatos`: carpeta con los JSON de la sede.
- `RabbitMQ`: `Host`, `Puerto`, `Usuario`, `Clave`, `VirtualHost`, `Exchange`.

`launchSettings.json` trae un perfil por sede: Liberia (5101), Alajuela (5102), SanJose (5103), Limon (5104).

## Comandos

```bash
dotnet build ConviTEC.sln
dotnet test ConviTEC.sln
docker compose up -d                                              # RabbitMQ local
dotnet run --project src/ConviTEC.Web --launch-profile Liberia    # una sede
dotnet run --project src/ConviTEC.Web --urls http://0.0.0.0:5101 --ConviTEC:SedeLocal=LIB   # otra máquina
```

## Flujo de trabajo con git

- Ramas: `main` (entregas estables) y `development` (trabajo diario). **Trabajar sobre `development`.**
- Solo se hace merge a `main` cuando una etapa compila y sus tests pasan.

## Convenciones

- Código, nombres y comentarios en **español** (identificadores sin tildes ni ñ: `Distancia`, `Anio`).
- Una clase pública por archivo; namespace por archivo (`namespace ConviTEC.Core.Grafos;`).
- Validar argumentos en los bordes (API, servicios) y lanzar excepciones claras o devolver resultados explícitos.
- Cada estructura de datos y algoritmo propio debe tener pruebas unitarias, incluyendo casos especiales (regla 5).

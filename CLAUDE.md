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
  grafo.json                -> sedes (código + ubicacionNodo) y 15 rutas { id, origen, destino, tiempo (min) }
  seed/                     -> SEMILLA versionada (solo lectura)
    catalogo.json           -> 16 productos
    inventarios/inventario-<CODIGO>.json -> inventario inicial por sede
  <CODIGO>/                 -> datos de la sede en tiempo de ejecución (ignorado por git)
    inventario.json, pedidos.json, ventas.json, inventario_global.json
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

## Dominio (`ConviTEC.Domain`)

| Namespace | Tipos | Reglas |
|---|---|---|
| `Catalogo` | `Producto` | Inmutable; código único normalizado a MAYÚSCULAS; precio ≥ 0; igualdad por código. |
| `Sedes` | `Sede` | `Codigo`, `Nombre`, `UbicacionNodo` (vértice del grafo). |
| `Inventarios` | `ItemInventario` | `Disponible = Cantidad - CantidadReservada`. `Reservar` → `StockInsuficienteException`; `LiberarReserva` (cancelación); `ConfirmarSalida` (entrega). |
| `Inventarios` | `InventarioRemoto`, `ExistenciaRemota` | Instantánea inmutable del inventario de OTRA sede (AVL por producto). |
| `Pedidos` | `Pedido`, `LineaPedido`, `EstadoPedido` | Estados `Reservando → PendienteEntrega → Entregado`, o `→ Cancelado` (con motivo). Transición inválida → `TransicionEstadoInvalidaException`. Líneas solo en `Reservando`; mismo producto desde varias sedes = línea partida; producto+sede repetido se rechaza. `SedesParticipantes` se calcula desde el detalle. |
| `Ventas` | `Venta`, `LineaVenta` | Se genera al entregar; identificada por `IdPedido` (una por pedido y sede); ≥ 1 línea. |

Los códigos (producto, sede, Id de pedido) se normalizan a mayúsculas en todo el sistema.

## Persistencia (`ConviTEC.Persistence`)

- `IRepositorioSede` (en `Core.Persistencia`) es el contrato; `RepositorioSedeJson` lo implementa.
- En memoria: inventario = AVL por código de producto; pedidos = AVL por Id; ventas = `ListaEnlazada`;
  inventario global = AVL por código de sede.
- Cada operación que modifica datos se guarda en el momento (archivo temporal + renombrar). Si falla, lanza
  `ErrorPersistenciaException` y revierte el cambio en memoria. Los objetos devueltos son las instancias
  vivas: tras mutarlos (`item.Reservar`, `pedido.Confirmar`) hay que llamar `GuardarItem(s)` / `ActualizarPedido`.
- Ids de pedido: `{SEDE}-NNNN` con consecutivo persistido (`GenerarIdPedido`); nunca reutiliza un Id existente.
- Carga tolerante: si un archivo falta, se inicializa (inventario desde la semilla, lo demás vacío). Si está vacío
  o corrupto, se renombra a `*.corrupto-FECHA` y se reinicializa. Si hay registros inválidos, se omiten solo esos
  y el original se copia a `*.omitidos-FECHA`. Todo queda en `ObtenerAdvertenciasCarga()`; nunca se cae.
- DTOs internos solo con arreglos `T[]`; los pedidos se reconstruyen repitiendo sus transiciones de dominio,
  así un archivo editado a mano no puede producir un estado imposible.

## Red de distribución (`ConviTEC.Core.Red` y `ConviTEC.Core.Entregas`)

- `GrafoDistribucion`: no dirigido, **matriz de adyacencia `int[,]`** (`SinArista = int.MaxValue`, diagonal 0),
  nombre → índice con `ArbolAVL` (sin distinguir mayúsculas). `Ruta` (Domain.Red) exige tiempo > 0, extremos no vacíos
  y distintos; se rechazan Id repetido y conexión repetida (en cualquier sentido). Las sedes se marcan por vértice.
- `EsAlcanzable` = BFS con `Cola` (para aceptar o rechazar pedidos; Liberia–Cañas es una componente aislada).
- `Dijkstra.Calcular` usa `MonticuloMinimo` (eliminación perezosa) → `ResultadoDijkstra` (distancias, predecesores,
  `ObtenerCamino`). Inalcanzable = resultado explícito (`CaminoMasCorto.EsAlcanzable == false`, tiempo null), no una excepción.
  Vértice inexistente → `ElementoNoEncontradoException`.
- `PlanificadorEntregas` (voraz): agrupa por destino, Dijkstra desde la ubicación actual, va al más cercano y repite.
  Empates: pedido más antiguo y luego nombre. Modo paso a paso `CalcularSiguienteEntrega`. No modifica pedidos;
  `RegistrarEntregas` los marca entregados con **TiempoTraslado = tiempo del tramo** (no el acumulado) y
  FechaEntrega = salida + acumulado.
- `CargadorRedJson` (Persistence) lee `data/grafo.json`: un archivo inexistente o corrupto lanza
  `ConfiguracionRedInvalidaException`; las rutas o sedes inválidas se omiten con advertencia.
- Valores de referencia: San José→Limón = 180 (vía Cartago–Paraíso–Turrialba), Cartago→Limón = 135.

## Configuración por sede

Sección `ConviTEC` de `src/ConviTEC.Web/appsettings.json`, sobreescribible por variables de entorno
(`ConviTEC__SedeLocal=LIB`, `ConviTEC__RabbitMQ__Host=192.168.1.10`, ...) o argumentos de línea de comandos.

- `SedeLocal`: código de la sede que ejecuta esta instancia (debe existir en `grafo.json`).
- `DirectorioDatos`: carpeta raíz de datos; la sede usa `{DirectorioDatos}/{SEDE}/` y la semilla `{DirectorioDatos}/seed/`.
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
- Un PR por etapa ("Etapa N: …"). Si el PR de la etapa anterior sigue abierto, la nueva etapa se trabaja en una
  rama `etapa-N-...` con PR apilado sobre `development`, para que cada PR muestre solo su etapa.

## Convenciones

- Código, nombres y comentarios en **español** (identificadores sin tildes ni ñ: `Distancia`, `Anio`).
- Una clase pública por archivo; namespace por archivo (`namespace ConviTEC.Core.Grafos;`).
- Validar argumentos en los bordes (API, servicios) y lanzar excepciones claras o devolver resultados explícitos.
- Cada estructura de datos y algoritmo propio debe tener pruebas unitarias, incluyendo casos especiales (regla 5).

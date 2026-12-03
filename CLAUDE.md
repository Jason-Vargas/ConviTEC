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
docker-compose.yml          -> RabbitMQ con panel web (usuario convitec/convitec)
docs/despliegue.md          -> cómo correr las sedes en varias computadoras
docs/uml.md                 -> diagramas Mermaid (clases por capa, arquitectura, secuencias)
docs/diseno.md              -> diseño DI1–DI4: requerimientos, alternativas, comparativa, validación y limitaciones
run-sedes.ps1 / run-sedes.sh -> levantan todas (o algunas) sedes en esta PC; leen las sedes de data/grafo.json
iniciar.ps1 / detener.ps1   -> Windows, doble clic: modo Local/Broker/Sede, Docker + RabbitMQ + sedes (procesos de Windows o, con Smart App Control, contenedores) / apagar todo
probar.ps1                  -> botón "Probar ConviTEC": dotnet test (en Docker si Smart App Control está activo) y cuántas pruebas pasaron
lib-convitec.ps1            -> funciones compartidas: detección de Smart App Control, Docker, sedes en contenedores (genera docker-compose.sedes.generado.yml, ignorado por git)
crear-accesos.ps1           -> accesos directos "Iniciar/Detener/Probar ConviTEC" en el escritorio (rutas absolutas calculadas)
README.md                   -> presentación y "Arranque con doble clic en Windows"
src/
  ConviTEC.DataStructures   -> estructuras propias (listas, pila, cola, AVL, montículo, MergeSort, QuickSort; el grafo está en Core.Red). Sin dependencias.
  ConviTEC.Domain           -> entidades (Sede, Producto, Existencia, Ruta, ...). -> DataStructures
  ConviTEC.Core             -> servicios de negocio, grafo de sedes, Dijkstra, estadísticas.
                               Define las INTERFACES de persistencia y mensajería. -> DataStructures, Domain
  ConviTEC.Persistence      -> implementación JSON de los repositorios. -> DataStructures, Domain, Core
  ConviTEC.Messaging        -> implementación RabbitMQ (RabbitMQ.Client 7.x, API async). -> DataStructures, Domain, Core
  ConviTEC.Web              -> minimal API + wwwroot (frontend). Composición de dependencias. -> todos
tests/
  ConviTEC.Tests            -> xUnit (Web/: API real en memoria con WebApplicationFactory + BusEnMemoria)
data/
  grafo.json                -> sedes (código, nombre, ubicacionNodo + ubicacion/latitud/longitud opcionales) y 15 rutas { id, origen, destino, tiempo (min) }
  seed/                     -> SEMILLA versionada (solo lectura)
    catalogo.json           -> 16 productos
    inventarios/inventario-<CODIGO>.json -> inventario inicial por sede
  <CODIGO>/                 -> datos de la sede en tiempo de ejecución (ignorado por git)
    inventario.json (existencias + reservas + mensajes procesados), pedidos.json, ventas.json, inventario_global.json,
    estadisticas_global.json (copias de las estadísticas de las demás sedes, recibidas por mensajes)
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
| `Sedes` | `Sede` | `Codigo`, `Nombre`, `UbicacionNodo` (vértice del grafo); opcionales `Ubicacion` (texto), `Latitud` y `Longitud`. |
| `Inventarios` | `ItemInventario` | `Disponible = Cantidad - CantidadReservada`. `Reservar` → `StockInsuficienteException`; `LiberarReserva` (cancelación); `ConfirmarSalida` (al aceptar el pedido). |
| `Inventarios` | `InventarioRemoto`, `ExistenciaRemota` | Instantánea inmutable del inventario de OTRA sede (AVL por producto). |
| `Pedidos` | `Pedido`, `LineaPedido`, `EstadoPedido` | Estados `Reservando → PendienteEntrega → Entregado`, o `→ Cancelado` (con motivo). Transición inválida → `TransicionEstadoInvalidaException`. Líneas solo en `Reservando`; mismo producto desde varias sedes = línea partida; producto+sede repetido se rechaza. `SedesParticipantes` se calcula desde el detalle. |
| `Ventas` | `Venta`, `LineaVenta` | Se genera al entregar; identificada por `IdPedido` (una por pedido y sede); ≥ 1 línea. |

Los códigos (producto, sede, Id de pedido) se normalizan a mayúsculas en todo el sistema.

## Persistencia (`ConviTEC.Persistence`)

- `IRepositorioSede` (en `Core.Persistencia`) es el contrato; `RepositorioSedeJson` lo implementa.
- **Pedidos pendientes (estructura propia, enunciado: "estructura definida por los estudiantes para almacenar los pedidos
  pendientes de entrega y el historial")**: el historial es el AVL de pedidos por Id (todos los estados) y los PENDIENTES
  tienen un índice propio, un segundo `ArbolAVL` en `RepositorioSedeJson` con clave = ticks de la fecha de creación + Id
  (recorrido in-orden = del más antiguo al más nuevo; `IRepositorioSede.ObtenerPedidosPendientes()`). Se mantiene al
  agregar/actualizar (entra al confirmar; sale al entregar o cancelar), se reconstruye al cargar `pedidos.json` y se
  revierte si la escritura falla; NO se guarda aparte en disco (una sola fuente de verdad). Se eligió un AVL y no una
  `Cola` porque las entregas siguen el orden del recorrido (destino más cercano), no el de llegada: hay que sacar
  elementos del medio y el AVL lo hace en O(log n) sin perder el orden. `ServicioEntregas.ObtenerPendientes()` lo usa.
- En memoria: inventario = AVL por código de producto; pedidos = AVL por Id; ventas = `ListaEnlazada`;
  inventario global = AVL por código de sede.
- Cada operación que modifica datos se guarda en el momento (archivo temporal + renombrar). Si falla, lanza
  `ErrorPersistenciaException` y revierte el cambio en memoria. Los objetos devueltos son las instancias
  vivas: tras mutarlos (`item.Reservar`, `pedido.Confirmar`) hay que llamar `GuardarItem(s)` / `ActualizarPedido`.
  **Pedidos (L-03 resuelta)**: como los servicios mutan la instancia viva y luego guardan, un pedido que no se pudo guardar
  vuelve en memoria a su estado anterior (`Pedido.CapturarEstado()` / `RestaurarEstado()`, foto `EstadoGuardadoPedido`): en
  `ServicioPedidos` (`CambiarYGuardar`: confirmar, cancelar, recuperar) y en `ServicioEntregas.PersistirEntregas`, que
  guarda los pedidos entregados de a uno (cada escritura de `pedidos.json` incluye todos los pedidos en memoria, así que
  primero se devuelven al estado anterior y se aplican y guardan de a uno; los no guardados siguen PendienteEntrega).
  Se eligió revertir en vez de trabajar sobre copias porque los servicios, la API y las pruebas comparten las instancias vivas.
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
- **Ubicación de la sede** (`Domain.Sedes.Sede`): además del vértice del grafo (`ubicacionNodo`), cada sede puede declarar en
  `grafo.json` una `ubicacion` descriptiva ("Liberia, Guanacaste") y coordenadas aproximadas `latitud`/`longitud` (grados
  decimales). Son opcionales e informativas: no intervienen en el cálculo de rutas. Se validan al cargar
  (`Sede.ValidarCoordenadas`: ambas o ninguna, latitud −90..90, longitud −180..180); si son inválidas se ignoran con
  advertencia y la sede se conserva. `GET /api/sede` las devuelve (`ubicacion`, `latitud`, `longitud`, también por sede en
  `sedes[]`) y el encabezado del frontend las muestra.
- `CargadorRedJson` (Persistence) lee `data/grafo.json`: un archivo inexistente o corrupto lanza
  `ConfiguracionRedInvalidaException`; las rutas o sedes inválidas se omiten con advertencia.
- Valores de referencia: San José→Limón = 180 (vía Cartago–Paraíso–Turrialba), Cartago→Limón = 135.

## Mensajería entre sedes (`Core.Mensajeria`, `Core.Reservas`, `ConviTEC.Messaging`)

- Core solo conoce `IBusMensajes` (publicar y manejador de entrada); `BusRabbitMq` (Messaging) lo implementa.
  En las pruebas se usa `BusEnMemoria` (tests/Mensajeria), sin RabbitMQ.
- Topología: exchange `convitec.directo` (direct) → cola durable `sede.{CODIGO}` (routing key = código);
  exchange `convitec.broadcast` (fanout) → cola durable `sede.{CODIGO}.difusion`. Mensajes persistentes,
  confirmaciones del publicador, ack manual después de procesar, prefetch 1 (orden de llegada).
- Sobre `MensajeSede`: Tipo, IdMensaje, IdCorrelacion, SedeOrigen, SedeDestino (null = difusión), Timestamp (UTC),
  Carga tipada (`Core.Mensajeria.Cargas`). `SerializadorMensajes` (Messaging) lo convierte a JSON; un mensaje mal
  formado se registra y se descarta.
- Tipos: SolicitudReserva, RespuestaReserva, ConfirmarReserva, LiberarReserva, ActualizacionInventario (instantánea
  completa del disponible), SolicitudSincronizacion (al conectar), ActualizacionEstadisticas (instantánea completa de
  ingresos por producto y pedidos entregados; siempre al FINAL del enum para no alterar los valores existentes).
- **Estadísticas globales por mensajes** (mismo patrón que el inventario global; requerimiento 14: ninguna sede lee
  archivos de otra): `SincronizadorEstadisticas` (Core.Estadisticas) publica la instantánea propia (al conectar en
  `SincronizarAsync`, al responder una `SolicitudSincronizacion` —solo a quien la pidió— y tras cada entrega que genera
  ventas: lo llama `EndpointsEntregas`) y recibe las ajenas: ignora las más viejas que la guardada, nunca guarda la propia
  sede, omite con advertencia registros inválidos o repetidos (`EstadisticasSede.Desde`). `ProcesadorMensajesSede` lo
  recibe como parámetro opcional (`null` = la sede no intercambia estadísticas).
- **Regla de propiedad**: solo `ParticipanteReservas` modifica el inventario local (con un `SemaphoreSlim`, para que
  dos pedidos no reserven el mismo stock) y difunde la instantánea tras cada cambio. Las demás sedes solo
  actualizan su copia (`inventario_global.json`) en `ProcesadorMensajesSede`; ignoran actualizaciones más viejas.
- Dos fases: `CoordinadorReservas.ReservarAsync` (solicitudes en paralelo; plazo `PlazoRespuestaSegundos`; sin
  respuesta = rechazo) → `ConfirmarAsync` o, si falla, liberación automática de las que aceptaron o no respondieron.
  La sede local se reserva directamente, sin mensaje.
- Reservas (`Domain.Inventarios.ReservaInventario`, inmutable) e Ids de mensajes procesados se guardan en
  `inventario.json` junto con las existencias: **una sola escritura atómica por operación**. Idempotencia doble: por
  IdMensaje y por estado de la reserva del pedido. Liberar sin reserva deja una "lápida", que rechaza una solicitud tardía.
- **Una sola instancia por sede**: si dos procesos o computadoras usan el mismo código de sede, RabbitMQ reparte los mensajes de
  `sede.{CODIGO}` entre ambos y cada uno recibe solo una parte (se pierden respuestas de reserva e inventarios). No se usan
  consumidores exclusivos (tras un corte de red la recuperación automática del cliente podría ser rechazada mientras el
  broker aún no cierra la conexión vieja). `BusRabbitMq.VerificarInstanciaUnicaAsync` cuenta los consumidores de las colas
  propias (`QueueDeclarePassive`) al conectar, al recuperar la conexión y cada 30 s (`ServicioMensajeriaSede`); si hay más de
  uno registra una advertencia y `GET /api/sede` devuelve `otraInstanciaConectada: true` (el frontend lo muestra en rojo).
  `iniciar.ps1` cuenta los consumidores por cola en su verificación de red y avisa; también avisa de las sedes que "ya
  estaban corriendo" (procesos viejos) y `detener.ps1` ya no se confunde con procesos terminados que el padre aún retiene.
  Un consumidor con IP origen distinta (p. ej. 192.168.x.x) es otra computadora; con Docker Desktop las conexiones locales
  aparecen como 172.x.0.1.
- Errores: broker caído → `ComunicacionNoDisponibleException`; reintentos de conexión al arrancar y recuperación
  automática después; error al procesar → se reencola una vez.
- Despliegue en varias PCs: ver `docs/despliegue.md`.

## Servicios de negocio (`Core.Inventario`, `Core.Pedidos`, `Core.Entregas`)

Orquestan todo; la API (Web) solo debe llamar a estos servicios.

- `ServicioInventario`: inventario local (in-orden del AVL); `AgregarUnidadesAsync` (si la sede no tenía el producto
  pero está en el catálogo global, lo registra con esos datos); `RegistrarProductoNuevoAsync` (código inexistente en
  todo el catálogo); `ObtenerCatalogoGlobal` (cada producto con una entrada por sede de la red: local exacta + copias,
  con `TieneDatos`). Toda modificación pasa por `ParticipanteReservas` (cerrojo, persistencia y difusión).
- `ServicioPedidos.RegistrarPedidoAsync(lineas, destino)`:
  1. Valida y reporta TODOS los errores (sin crear pedido ni consumir Id); combina productos repetidos.
  2. Destino inalcanzable → Cancelado con la componente ("Liberia solo puede entregar en su componente: Liberia, Cañas").
     **La alcanzabilidad solo valida el DESTINO de entrega** (enunciado: "Guanacaste forma un componente aislado; su sede
     puede abastecerse del inventario global, pero sus vehículos únicamente pueden entregar en destinos alcanzables").
  3. `PlanificadorAbastecimiento.Planificar(sedeLocal, lineas, disponibilidades)`: local primero; luego **cualquier otra
     sede con datos y disponibilidad > 0**, esté o no conectada por el grafo, de mayor disponibilidad (MergeSort; empate
     por código), partiendo cantidades. El enunciado supone que el traslado entre sedes se hace antes del despacho, sin
     tiempo ni costo. No alcanza → Cancelado con lo que falta ("hay X disponibles en las demás sedes y la local").
     La sede receptora nunca suma inventario: el pedido es una venta, no un traslado.
  4. Guarda el pedido en Reservando → `CoordinadorReservas` (si algo falla libera todo → Cancelado con motivo).
  5. Confirma en todas → **PendienteEntrega con stock ya descontado**. Confirmación no publicada → aceptado con advertencia.
  `RecuperarAsync` (al conectar): cancela y libera los pedidos que quedaron en Reservando y reenvía ConfirmarReserva de
  los PendienteEntrega (idempotente).
- `ServicioEntregas`: pendientes propios; `CalcularSiguienteEntrega` y `PlanificarRecorrido` (sin efectos);
  `EjecutarSiguienteEntrega` (paso a paso: se pasa la ubicación y el acumulado anteriores) y `EjecutarRecorridoCompleto`.
  **Salidas diarias** (`HorarioSalidas`, `Core.Entregas`): el enunciado fija dos salidas por día (11:00 a. m. y 3:00 p. m.)
  desde la sede donde se registraron los pedidos. Las horas NO están en el código: `ConviTEC:SalidasDiarias`
  (["11:00","15:00"] en appsettings.json), validadas al arrancar (HH:mm, sin repetidas, al menos una). Cada recorrido
  corresponde a UNA salida: `ProximaSalida(ahora)` por defecto (después de las 15:00 → 11:00 del día siguiente; una hora
  exacta cuenta como próxima) o la que elija el usuario (debe ser una hora configurada, de hoy a 7 días). Solo entran los
  pedidos PendienteEntrega creados ESTRICTAMENTE antes de la hora de la salida (`ObtenerPendientesParaSalida`); los demás
  esperan a la siguiente. FechaEntrega = hora de salida + minutos acumulados hasta la parada (también en el paso a paso:
  el cliente reenvía la salida que le devolvió el primer paso, así no cambia a mitad del recorrido).
  Al entregar: Entregado + FechaEntrega + TiempoTraslado (tramo) y una `Venta` en la sede receptora (líneas partidas
  combinadas). Guarda el pedido y luego la venta; `RegistrarVentasFaltantes` (al arrancar) completa las que falten.
- `ServicioEstadisticas` (`Core.Estadisticas`, solo lectura, solo `IRepositorioSede`): historial de ventas e historial
  de pedidos (filtro opcional por estado) ordenables por fecha (`OrdenFecha`, por defecto lo más reciente primero;
  empate por Id); pendientes (los más antiguos primero); ingresos totales; ingresos por producto y producto estrella
  (AVL por código con Σ cantidad × precio de cada venta; empate → todos, por código; sin ventas → resultado explícito);
  peores pedidos (₡ / min de tramo, MergeSort ascendente, empate → más antiguo y luego Id). **Tiempo 0** (entrega en la
  propia sede): rendimiento indefinido (`null`), fuera del ranking y reportado aparte en `ObtenerSinTraslado()`.
  Solo cuenta pedidos con `SedeReceptora` = la sede (el repositorio guarda también pedidos ajenos en los que participa).
- `ServicioEstadisticasGlobales` (`Core.Estadisticas`): combina el resumen local (`ServicioEstadisticas`) con las copias
  remotas de `IRepositorioEstadisticasGlobales` (Core.Persistencia; impl. `RepositorioEstadisticasGlobalesJson`, AVL por
  código de sede, mismas carga tolerante y escritura atómica que el resto). Producto estrella global e ingresos por producto
  (AVL por código de producto + MergeSort; cada producto trae su desglose `AporteSede` por sede; empate → todos, por código;
  sin ventas → resultado explícito) y peores pedidos de toda la cadena (₡/min; empate → más antiguo, sede e Id; tiempo 0 →
  aparte). Cada resultado trae la **cobertura** (`CoberturaSede` por cada sede de `grafo.json`: si hay datos y la fecha de la
  última actualización). `CrearInstantaneaLocal()` es lo que se difunde (`EstadisticasSede`: ingresos + `PedidoEntregadoSede`).
  Las copias remotas dejan de crecer si una sede se apaga: sus cifras quedan como la última instantánea recibida.

## API y frontend (`ConviTEC.Web`)

- `Api/Endpoints/*`: una clase por área; solo llaman servicios de Core y `MapeadorDtos` (dominio → DTO).
  `Api/Dtos/*`: records con arreglos `T[]` (las solicitudes son clases con propiedades opcionales, para validar y
  reportar en español). JSON camelCase, enums como texto.
- Rutas: `GET /api/sede` (alias `/api/salud`), `/api/grafo`, `/api/inventario/local`, `POST /api/inventario/agregar`
  (producto conocido → suma unidades; desconocido → exige nombre, categoría y precio), `/api/catalogo/global`,
  `POST /api/pedidos`, `GET /api/pedidos?estado=&orden=asc|desc`, `/api/pedidos/pendientes`, `/api/entregas/siguiente?desde=&acumulado=&salida=`,
  `/api/entregas/plan?salida=`, `/api/entregas/salidas` (horas configuradas, próxima y siguientes), `POST /api/entregas/entregar-siguiente`
  (cuerpo opcional `{desde, tiempoAcumulado, salida}`), `POST /api/entregas/recorrido-completo` (cuerpo opcional `{salida}`;
  `salida` = "2026-12-03T11:00"; sin ella, la próxima; las respuestas incluyen la `salida` usada), `/api/ventas?orden=`, `/api/estadisticas/producto-estrella`,
  `/api/estadisticas/ingresos-por-producto`, `/api/estadisticas/peores-pedidos?n=5`; globales (toda la cadena, cada
  respuesta con `cobertura[]` y `notaCobertura`, p. ej. "Sin datos de: LIB"): `/api/estadisticas/global/producto-estrella`,
  `/api/estadisticas/global/ingresos-por-producto` y `/api/estadisticas/global/peores-pedidos?n=5`.
- `POST /api/pedidos` responde siempre `ResultadoPedidoDto`: **201** aceptado · **400** inválido (no se crea) ·
  **422** rechazado por negocio (queda Cancelado con motivo).
- Errores: `ManejadorErroresApi` (middleware) traduce excepciones a `ErrorDto {estado, error, detalles[]}`:
  400 `SolicitudInvalidaException`/`ArgumentException`/JSON inválido · 404 `ElementoNoEncontradoException` ·
  409 duplicado/stock/transición · 503 `ComunicacionNoDisponibleException` · 500 persistencia o inesperado (sin
  detalles internos). La ruta comodín `/api/{**resto}` responde 404, 405 (otro método) o 415 (cuerpo sin JSON).
- Entregas paso a paso: el servidor no guarda el progreso; el cliente reenvía `UbicacionFinal`, `TiempoTotalMinutos` y la
  `salida` (11:00 o 15:00) que le devolvió el primer paso. Cada llegada = hora de salida + acumulado (nunca antes de la creación
  del pedido, porque solo entran los pedidos creados antes de la salida).
- Frontend (`wwwroot`, JS vanilla en módulos): `js/api.js` (fetch + `ErrorApi`), `js/grafo.js` (SVG; posiciones por
  fuerzas deterministas, una franja por componente conexa y rotación por eje principal; las coordenadas opcionales de
  grafo.json son informativas y no se usan para dibujar), `js/app.js` (pestañas por `#hash`, catálogo global refrescado cada 5 s con celdas que cambian
  resaltadas, estado del recorrido en `sessionStorage`). Todo texto de la API se escapa (`esc`). La pestaña "Ventas y
  estadísticas" tiene un selector `.segmentado` "Esta sede | Global": en Global muestra ingresos de la cadena, producto estrella
  global, desglose por sede, peores pedidos con columna Sede y la nota de cobertura; el historial de ventas es siempre local.

## Configuración por sede

Sección `ConviTEC` de `src/ConviTEC.Web/appsettings.json`, sobreescribible por variables de entorno
(`ConviTEC__CodigoSede=LIB`, `ConviTEC__RabbitMQ__Host=192.168.1.10`, ...) o argumentos (`--ConviTEC:CodigoSede=LIB`).
Se lee en `Web/Configuracion/OpcionesSede` y se valida al arrancar (sede inexistente → la sede no arranca y lista las
disponibles). Atajos de línea de comandos (`Web/Configuracion/ArgumentosSede`): `--sede`, `--puerto`, `--rabbit`,
`--rabbit-puerto`, `--datos` (forma `--sede SJO` o `--sede=SJO`).

- `CodigoSede`: código de la sede que ejecuta esta instancia (debe existir en `grafo.json`).
- `DirectorioDatos`: carpeta raíz de datos; la sede usa `{DirectorioDatos}/{SEDE}/` y la semilla `{DirectorioDatos}/seed/`.
- `PuertoHttp` (opcional): escucha en `http://0.0.0.0:{puerto}`. `PlazoRespuestaSegundos`: espera de reservas (5).
- `SalidasDiarias`: horas de salida de los vehículos (HH:mm), p. ej. `["11:00", "15:00"]`. Para sobrescribirlas con variables de entorno
  indicar la lista completa por posición (`ConviTEC__SalidasDiarias__0=09:00`, `ConviTEC__SalidasDiarias__1=14:00`).
- `RabbitMQ`: `Host`, `Puerto`, `Usuario`, `Clave`, `VirtualHost`, `ExchangeDirecto`, `ExchangeDifusion`, `SegundosEntreReintentos`.

`launchSettings.json` trae un perfil por sede: Liberia (5101), Alajuela (5102), SanJose (5103), Limon (5104).

## Comandos

```bash
dotnet build ConviTEC.sln
dotnet test ConviTEC.sln
docker compose up -d                                              # RabbitMQ local
dotnet run --project src/ConviTEC.Web --launch-profile Liberia    # una sede
dotnet run --project src/ConviTEC.Web -- --sede SJO --puerto 5103 --rabbit 192.168.1.50   # atajos (otra PC)
.\run-sedes.ps1 -IniciarRabbit -AbrirNavegador                    # todas las sedes en esta PC (Windows, una ventana c/u)
./run-sedes.sh --iniciar-rabbit                                   # ídem en bash (logs/<SEDE>.log, Ctrl+C detiene)
powershell -ExecutionPolicy Bypass -File .\iniciar.ps1            # menú de modos (Local/Broker/Sede); abre Docker Desktop si hace falta; -Modo -Sedes -RabbitHost -Docker -SinDocker -SinPausa -SinNavegador
powershell -ExecutionPolicy Bypass -File .\detener.ps1            # cierra solo procesos de src\ConviTEC.Web\bin\ + compose down
powershell -ExecutionPolicy Bypass -File .\probar.ps1                # dotnet test + resumen (Docker si Smart App Control está activo); -Docker, -SinPausa
powershell -ExecutionPolicy Bypass -File .\crear-accesos.ps1      # accesos directos en el escritorio (Iniciar, Detener y Probar)
```

## Smart App Control y Docker (Windows)

- **Problema**: con Smart App Control (SAC) *Activado*, Windows bloquea las DLL recién compiladas (no firmadas): error
  `0x800711C7` "Una directiva de Control de aplicaciones bloqueó este archivo"; las sedes se cierran al arrancar y `dotnet test`
  falla. **No se toca la configuración de seguridad de Windows**: se ejecuta en contenedores Linux, que SAC no controla.
- **Todo se usa con los accesos del escritorio** (Iniciar, Detener, Probar ConviTEC), sin escribir comandos; las opciones se
  preguntan en pantalla en español (modo 1 Local, 2 Broker, 3 Sede; sedes de esta PC; IP del broker).
- **Detección** (`lib-convitec.ps1`): `Test-SmartAppControlActivo` lee `HKLM\SYSTEM\CurrentControlSet\Control\CI\Policy`,
  `VerifiedAndReputablePolicyState` (1 = activado). Si está activo, `iniciar.ps1` avisa y usa Docker; si no, intenta procesos
  de Windows y, si una sede se cierra y `Test-CompilacionBloqueada` confirma el bloqueo (carga las DLL en un proceso aparte),
  cierra esos procesos y pasa a Docker solo. `-Docker` fuerza Docker y `-SinDocker` lo evita.
- **Sedes en Docker** (`Start-SedesDocker`): se genera `docker-compose.sedes.generado.yml` desde `data/grafo.json` (ninguna sede
  escrita a mano; puerto = 5101 + posición). Un servicio `compilar` (imagen `mcr.microsoft.com/dotnet/sdk:8.0`, contenedor
  `convitec-compilar`) copia el código SIN `bin/`/`obj/` de Windows, hace `dotnet publish` UNA vez en el volumen `convitec-app`
  (se omite si la huella del código no cambió) y cada sede (`convitec-sede-<cod>`, etiquetas `convitec.rol`/`convitec.sede`) usa
  esa publicación: `--sede X --puerto P --rabbit <rabbitmq | IP del broker> --datos /data`, puerto publicado en 0.0.0.0, `data/`
  del host montada en `/data` y `TZ` = zona de Windows (las salidas son hora local). Nunca se levanta dos veces la misma sede
  (si su contenedor ya corre, se omite). Modo Local/Broker: `rabbitmq` por la red de compose; modo Sede: la IP del broker remoto.
- **Errores**: si un contenedor se cierra, `Get-ErrorContenedorSede` muestra en español lo último que dijo (con pistas: puerto
  ocupado, `grafo.json` ausente...). `detener.ps1` quita los contenedores por etiqueta y el compose generado.
- **Pruebas**: `probar.ps1` (botón "Probar ConviTEC") copia el repo a un contenedor (de solo lectura, sin `bin/`/`obj/`) y corre
  `dotnet test`; muestra "N superadas, M fallidas". Las pruebas de fallo de escritura usan `ArchivoNoEscribible` (reemplaza el
  JSON por una carpeta) y funcionan igual en Windows y Linux.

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

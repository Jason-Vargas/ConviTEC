# Documento de diseño de ConviTEC

Curso Algoritmos y Estructuras de Datos 1 (TEC). ConviTEC es una cadena de tiendas con varias sedes (Liberia,
Alajuela, San José y Limón, configurables) que administran su inventario, comparten existencias, atienden pedidos y
reparten por una red vial modelada como grafo. Los diagramas completos están en [`uml.md`](uml.md).

- [DI1. Requerimientos](#di1-requerimientos)
- [DI2. Alternativas de solución](#di2-alternativas-de-solución)
- [DI3. Comparativa, selección y diseño elegido](#di3-comparativa-selección-y-diseño-elegido)
- [DI4. Validación](#di4-validación)

---

## DI1. Requerimientos

### Requerimientos funcionales

| ID | Requerimiento |
|---|---|
| RF-01 | Las sedes y rutas se configuran en `data/grafo.json`; ninguna está escrita en el código. Cada sede declara su vértice y, opcionalmente, una ubicación descriptiva y coordenadas aproximadas (validadas al cargar, informativas). |
| RF-02 | Cada sede consulta su inventario, agrega unidades y registra productos nuevos. |
| RF-03 | Cada sede ve un catálogo global: la disponibilidad de cada producto en todas las sedes. |
| RF-04 | El catálogo y el inventario usan una estructura de datos propia con búsqueda por código y listado ordenado. |
| RF-05 | Cada sede guarda sus datos en sus propios archivos JSON y los recupera al reiniciar. |
| RF-06 | Las sedes se comunican solo por RabbitMQ y mantienen copias actualizadas del inventario ajeno. |
| RF-07 | Se registran pedidos de uno o varios productos con un destino; se informan todos los errores de la entrada. |
| RF-08 | El pedido se abastece primero de la sede local y luego de cualquier otra sede con stock del inventario global (esté o no conectada por el grafo), partiendo cantidades. La alcanzabilidad solo limita el destino de entrega (RF-10). |
| RF-09 | El stock de otras sedes se reserva en dos fases: reservar y luego confirmar, o liberar si algo falla. |
| RF-10 | Un pedido a un destino inalcanzable se rechaza y se explica qué puede alcanzar la sede. |
| RF-11 | La red es un grafo con matriz de adyacencia y las rutas más cortas se calculan con Dijkstra propio. |
| RF-12 | Las entregas se planifican hacia el destino más cercano, paso a paso o como recorrido completo. |
| RF-20 | Cada sede tiene dos salidas diarias (11:00 y 15:00, configurables). Un recorrido corresponde a una salida, solo incluye los pedidos creados antes de esa hora y la fecha de entrega es la hora de salida más los minutos acumulados. |
| RF-13 | Se consultan el historial de pedidos y los pedidos pendientes. |
| RF-14 | Cada entrega genera una venta y se consulta el historial de ventas. |
| RF-15 | Se calculan los ingresos por producto y el producto estrella (con empates). |
| RF-16 | Se listan los peores pedidos por colones por minuto de traslado. |
| RF-17 | Las estadísticas de toda la cadena se calculan con datos recibidos por mensajes e indican su cobertura. |
| RF-18 | Cada sede ofrece una interfaz web y una API REST. |
| RF-19 | Al reiniciar, la sede resuelve las operaciones que quedaron a medias. |

### Requerimientos no funcionales

| ID | Categoría | Requerimiento |
|---|---|---|
| RNF-01 | Restricción del curso | Sin colecciones nativas, LINQ ni ordenamientos de librería; el compilador lo impide. |
| RNF-02 | Restricción del curso | Sin base de datos. |
| RNF-03 | Mantenibilidad | Programación orientada a objetos con capas separadas y dependencias en un solo sentido. |
| RNF-04 | Portabilidad | Las sedes pueden correr en computadoras distintas; broker, puertos y rutas son configurables. |
| RNF-05 | Tolerancia a fallos | La caída del broker o de una sede no detiene a las demás; los mensajes mal formados se descartan. |
| RNF-06 | Integridad | No se vende dos veces el mismo stock y un mensaje repetido no duplica efectos. |
| RNF-07 | Durabilidad | La escritura de cada archivo es atómica y un archivo dañado no impide arrancar. |
| RNF-08 | Robustez | Los casos especiales (vacíos, inexistentes, duplicados, inalcanzables, entradas inválidas) tienen respuesta clara. |
| RNF-09 | Rendimiento | La búsqueda e inserción en el inventario son O(log n) en el peor caso. |
| RNF-10 | Facilidad de prueba | La lógica se puede probar sin RabbitMQ ni red. |
| RNF-11 | Seguridad de la información | Se validan las entradas, la interfaz escapa los textos y los errores internos no exponen detalles. |

### Consideraciones de salud, costo, ambiente y sociedad

| ID | Aspecto | ¿Aplica? | Requerimiento o justificación |
|---|---|---|---|
| RNF-12 | Salud y seguridad pública | **No aplica** | El sistema no controla vencimientos, cadena de frío, vehículos ni jornadas de quienes reparten. Ninguna de sus decisiones afecta directamente la salud o la integridad de las personas. Si se agregaran perecederos o conductores, habría que definirlo. La protección de los datos se trata en RNF-11. |
| RNF-13 | Costo total de la vida | Sí | Costo de licencias bajo: .NET 8 y RabbitMQ son de código abierto y no hay servidor de base de datos. Corre en computadoras comunes. Agregar una sede o una ruta es editar archivos, sin recompilar. Docker Desktop es gratuito para uso educativo y empresas pequeñas, pero no para todas las organizaciones; RabbitMQ también se puede instalar sin Docker ([`despliegue.md`](despliegue.md)). Quedan fuera de este análisis los costos de equipos, energía, soporte y respaldos. |
| RNF-14 | Carbono neto cero | Parcial | El sistema **no logra ni mide** carbono neto cero: no calcula combustible ni emisiones y no compensa nada. Lo que aporta es reducir tiempo de manejo: cada tramo usa la ruta más corta (Dijkstra) y los pedidos de un mismo destino se entregan en una sola visita. |
| RNF-15 | Recursos | Sí | Usa pocos recursos: un proceso por sede, archivos locales y un solo broker compartido. Las estructuras viven en memoria. |
| RNF-16 | Culturales | Sí | Interfaz, mensajes y errores en español; montos en colones; sedes y rutas con nombres de lugares de Costa Rica. |
| RNF-17 | Sociales | Sí | Una sede sigue atendiendo con su stock aunque falle la comunicación. Los rechazos explican el motivo para que el personal pueda responder al cliente. No se guardan datos personales de clientes: un pedido solo tiene productos y destino. |
| RNF-18 | Ambientales | Sí, indirecto | Ver las dos relaciones siguientes. |

**Rutas más cortas, combustible y emisiones.** Para un mismo vehículo y condiciones parecidas, menos tiempo de
manejo suele significar menos combustible y menos emisiones. Por ejemplo, de San José a Limón el sistema elige
180 min en vez de las alternativas de 190 y 225 min. Límites: el peso del grafo es **tiempo**, no distancia ni
consumo (no considera pendientes ni tráfico), y el planificador es voraz, así que cada tramo es óptimo pero **el
recorrido completo puede no serlo**.

**Inventario compartido, desperdicio y sobrestock.** Como una sede puede usar el stock de otra, no hace falta que
todas guarden reservas grandes de cada producto, y las existencias que a una le sobran sirven para los pedidos de
otra. Eso puede reducir el sobrestock y el desperdicio. Límites: el sistema **no modela el traslado físico** de la
mercadería de una sede a otra: el enunciado supone que ese traslado se hace antes del despacho, sin tiempo ni costo, y
el recorrido sale de la sede que recibe el pedido. Tampoco se modelan los vencimientos. Por eso no se puede cuantificar un ahorro neto de emisiones o de desperdicio.

---

## DI2. Alternativas de solución

Se comparan alternativas para los dos aspectos que más condicionan el diseño.

### Aspecto A: consistencia de las reservas entre sedes

#### Alternativa A1: reserva distribuida en dos fases

Cada sede es dueña de su inventario. La sede que recibe el pedido coordina: pide reservar a cada sede que aporta y,
si todas aceptan, confirma; si no, libera.

```mermaid
flowchart LR
    C["Sede receptora<br/>(coordinadora)"] -->|1. SolicitudReserva| P1["Sede participante<br/>su inventario"]
    C -->|1. SolicitudReserva| P2["Sede participante<br/>su inventario"]
    P1 -->|2. RespuestaReserva| C
    P2 -->|2. RespuestaReserva| C
    C -->|"3. Confirmar o Liberar"| P1
    C -->|"3. Confirmar o Liberar"| P2
```

- A favor: no hay un dueño central de los datos; una sede caída solo afecta a los pedidos que la necesitan; cada
  sede vende su propio stock aunque no haya comunicación.
- En contra: más mensajes y más estados (reservada, confirmada, liberada); hacen falta plazos, idempotencia y
  recuperación.

#### Alternativa A2: sede coordinadora central

Una sede central guarda el inventario de toda la cadena y es la única que descuenta stock. Las demás le envían cada
pedido y cada reabastecimiento.

```mermaid
flowchart LR
    S1["Sede A"] -->|"pedido"| H["Sede central<br/>inventario de TODAS<br/>un solo cerrojo"]
    S2["Sede B"] -->|"pedido"| H
    S3["Sede C"] -->|"pedido"| H
    H -->|"aceptado o rechazado"| S1
    H -->|"aceptado o rechazado"| S2
    H -->|"aceptado o rechazado"| S3
```

- A favor: la consistencia es simple (una sola decisión y una sola escritura); no hay reservas parciales.
- En contra: punto único de falla (sin la central nadie vende, ni su propio stock) y las sedes dejan de tener sus
  propios datos.

### Aspecto B: estructura del catálogo y del inventario

#### Alternativa B1: árbol AVL

```mermaid
flowchart TD
    R(("P004")) --> I(("P002"))
    R --> D(("P006"))
    I --> I1(("P001"))
    I --> I2(("P003"))
    D --> D1(("P005"))
    D --> D2(("P007"))
```

Búsqueda, inserción y eliminación O(log n) en el peor caso; el recorrido in-orden entrega los códigos ordenados.

#### Alternativa B2: tabla hash con encadenamiento

```mermaid
flowchart LR
    K["código"] --> H["función hash<br/>mod m"]
    H --> T["arreglo de m cubetas"]
    T --> B0["0: P004, P001"]
    T --> B1["1: vacía"]
    T --> B2["2: P002"]
```

Búsqueda e inserción O(1) en promedio y O(n) en el peor caso. Necesita una función hash propia, redimensionar la
tabla y **ordenar aparte** cada listado (O(n log n)).

#### Alternativa B3: árbol B

```mermaid
flowchart TD
    R["P004 | P008"] --> A["P001 | P002 | P003"]
    R --> B["P005 | P006 | P007"]
    R --> C["P009 | P010"]
```

Árbol balanceado con varias claves por nodo: O(log n) y listado ordenado. Su ventaja principal es reducir lecturas
de disco por páginas; la división y fusión de nodos es más laboriosa de implementar y probar.

---

## DI3. Comparativa, selección y diseño elegido

Escala: ✔ lo cumple bien · ◐ lo cumple con costo o con límites · ✘ no lo cumple. Es una evaluación de diseño. Solo
las alternativas elegidas (A1 y B1) se implementaron y probaron; las demás no se midieron.

### Aspecto A: consistencia de reservas

| Criterio | A1: dos fases distribuido | A2: sede central |
|---|---|---|
| RF-05 datos propios por sede | ✔ cada sede escribe solo lo suyo | ✘ el inventario vive en la central |
| RF-06 comunicación solo por RabbitMQ | ✔ | ✔ |
| RF-08 abastecimiento desde varias sedes | ✔ con coordinación | ✔ directo |
| RF-09 reservar, confirmar o liberar | ✔ es el protocolo mismo | ◐ basta una operación, no hay dos fases |
| RNF-04 varias computadoras | ✔ | ✔ si todas llegan a la central |
| RNF-06 sin sobreventa | ✔ cada dueña serializa con un cerrojo | ✔ un solo cerrojo |
| Complejidad | ◐ alta: plazos, idempotencia, lápidas, recuperación | ✔ baja |
| Tolerancia a fallos (RNF-05) | ✔ falla parcial; la venta local sigue | ✘ la central es punto único de falla |
| Facilidad de prueba (RNF-10) | ◐ muchos casos, pero se prueban con un bus en memoria | ✔ menos casos |

**Selección: A1** (implementada). A2 es más sencilla, pero incumple RF-05 y detiene a toda la cadena si cae una
sede. El costo de A1 se controla así: un solo punto modifica el inventario (`ParticipanteReservas`), cada operación
es una sola escritura atómica y la lógica se prueba con `BusEnMemoria`.

Aclaración: A1 está **inspirada en el compromiso en dos fases, pero no es un 2PC completo**. La confirmación no
espera acuse, no hay bitácora de transacción independiente y las reservas no vencen. Sus consecuencias están en
[Limitaciones conocidas](#limitaciones-conocidas).

### Aspecto B: estructura del catálogo e inventario

| Criterio | B1: AVL | B2: tabla hash | B3: árbol B |
|---|---|---|---|
| RF-02 y RF-04 buscar por código | ✔ O(log n) | ✔ O(1) promedio | ✔ O(log n) |
| RF-03 listado ordenado | ✔ in-orden O(n) | ✘ ordenar cada vez, O(n log n) | ✔ O(n) |
| RNF-09 garantía en el peor caso | ✔ O(log n) | ✘ O(n) | ✔ O(log n) |
| RF-05 reconstrucción desde JSON | ✔ n inserciones, O(n log n) | ✔ O(n) promedio | ✔ O(n log n) |
| Complejidad de implementación | ◐ rotaciones | ◐ hash y redimensionamiento | ✘ división y fusión de nodos |
| Tolerancia a fallos | Igual en las tres: la durabilidad la da la persistencia | | |
| Facilidad de prueba (RNF-10) | ✔ invariantes verificables (orden, altura, balance) | ◐ depende de la distribución del hash | ◐ más invariantes |
| Reutilización | ✔ índice de pedidos, reservas, grafo y estadísticas | ◐ no sirve donde se necesita orden | ✔ |

**Selección: B1** (implementada en `ArbolAVL`). El catálogo se muestra ordenado por código, los códigos llegan casi
en orden (P001, P002…) y eso convertiría un árbol binario de búsqueda sin balanceo en una lista. El AVL da O(log n)
garantizado y el listado ordenado sin pasos extra. Los datos caben en memoria, así que la ventaja del árbol B no se
aprovecha.

### Diseño de la solución elegida

| Tema | Diagrama |
|---|---|
| Capas y clases principales | [Vista general](uml.md#1-vista-general) |
| Estructuras propias (incluye el AVL) | [DataStructures](uml.md#2-capa-datastructures) |
| Entidades y estados del pedido | [Domain](uml.md#3-capa-domain) |
| Red, entregas, reservas, mensajería y estadísticas | [Core](uml.md#4-capa-core) |
| Persistencia, RabbitMQ y API | [Persistence, Messaging y Web](uml.md#5-persistence-messaging-y-web) |
| Despliegue | [Arquitectura](uml.md#6-arquitectura-de-despliegue) |
| Reserva en dos fases | [Secuencia 7.1](uml.md#71-pedido-con-stock-de-otra-sede-reserva-en-dos-fases) |
| Sincronización | [Secuencia 7.2](uml.md#72-sincronización-de-inventario-y-estadísticas) |
| Entregas con Dijkstra | [Secuencia 7.3](uml.md#73-entrega-paso-a-paso-con-dijkstra) |

### Arquitectura de despliegue

Cuatro instancias de la misma aplicación; entre ellas solo viaja RabbitMQ (sin HTTP, archivos ni base de datos
compartidos). Cada sede guarda sus propios archivos en `data/{CODIGO}/`.

```mermaid
flowchart TB
    subgraph LIB["Sede LIB (puerto 5101)"]
        NL["Navegador"] -->|HTTP| AL["ConviTEC.Web<br/>API + wwwroot"]
        AL --> FL[("data/LIB/*.json")]
    end
    subgraph ALA["Sede ALA (puerto 5102)"]
        NA["Navegador"] -->|HTTP| AA["ConviTEC.Web<br/>API + wwwroot"]
        AA --> FA[("data/ALA/*.json")]
    end
    subgraph MQ["RabbitMQ (puerto 5672)"]
        D{{"convitec.directo<br/>(direct)"}}
        F{{"convitec.broadcast<br/>(fanout)"}}
        QD["colas sede.CODIGO"]
        QF["colas sede.CODIGO.difusion"]
        D -->|"routing key = código"| QD
        F -->|copia a todas| QF
    end
    subgraph SJO["Sede SJO (puerto 5103)"]
        NS["Navegador"] -->|HTTP| AS["ConviTEC.Web<br/>API + wwwroot"]
        AS --> FS[("data/SJO/*.json")]
    end
    subgraph LIM["Sede LIM (puerto 5104)"]
        NM["Navegador"] -->|HTTP| AM["ConviTEC.Web<br/>API + wwwroot"]
        AM --> FM[("data/LIM/*.json")]
    end
    AL <-->|AMQP| MQ
    AA <-->|AMQP| MQ
    AS <-->|AMQP| MQ
    AM <-->|AMQP| MQ
```

### Reserva en dos fases (pedido con stock de otra sede)

Ejemplo: SJO recibe un pedido de un producto que solo tiene LIM. Solo se valida la alcanzabilidad del **destino**; el
stock puede salir de cualquier sede con existencias, esté o no conectada por el grafo (RF-08).

```mermaid
sequenceDiagram
    autonumber
    actor U as Usuario
    participant SP as SJO ServicioPedidos
    participant C as SJO CoordinadorReservas
    participant G as SJO GestorRespuestasPendientes
    participant PS as SJO ProcesadorMensajesSede
    participant MQ as RabbitMQ
    participant PL as LIM ProcesadorMensajesSede
    participant RL as LIM ParticipanteReservas

    U->>SP: POST /api/pedidos
    SP->>SP: validar, EsAlcanzable (BFS) solo del destino y PlanificadorAbastecimiento (cualquier sede con stock)
    SP->>SP: AgregarPedido (Reservando)
    SP->>C: ReservarAsync(id, asignaciones)
    Note over C: Las sedes se piden en paralelo. La parte local no usa mensajes
    C->>G: Registrar(IdMensaje, plazo de 5 s)
    C->>MQ: SolicitudReserva (directo a LIM)
    MQ->>PL: cola sede.LIM
    PL->>RL: ReservarAsync
    RL->>RL: con cerrojo: reservar copias y GuardarOperacionReserva
    RL->>MQ: ActualizacionInventario (difusión)
    RL-->>PL: RespuestaReservaCarga
    PL->>MQ: RespuestaReserva (IdCorrelacion = IdMensaje de la solicitud)
    MQ->>PS: cola sede.SJO
    PS->>G: EntregarRespuesta
    G-->>C: completa la espera

    alt Todas las sedes aceptan
        C-->>SP: Exitosa
        SP->>C: ConfirmarAsync(id, sedes)
        C->>MQ: ConfirmarReserva
        Note over C,MQ: No espera respuesta. Si no se puede publicar, el pedido queda aceptado con advertencia
        MQ->>PL: ConfirmarReserva
        PL->>RL: ConfirmarAsync: ConfirmarSalida (descuenta)
        RL->>MQ: ActualizacionInventario (difusión)
        SP->>SP: pedido.Confirmar y ActualizarPedido
        SP-->>U: 201 PendienteEntrega
    else Una sede rechaza, no responde o no hay broker
        Note over C: Se libera en las que aceptaron y en las que no respondieron
        C->>MQ: LiberarReserva
        MQ->>PL: LiberarReserva
        PL->>RL: LiberarAsync (si no había reserva, guarda una lápida)
        C-->>SP: no exitosa, con motivo
        SP->>SP: pedido.Cancelar(motivo)
        SP-->>U: 422 Cancelado
    end
```

Los demás diagramas (clases por capa, sincronización y entregas con Dijkstra) están en [uml.md](uml.md).

Decisiones principales:

1. **Capas con inversión de dependencias:** `Core` define `IRepositorioSede`, `IRepositorioEstadisticasGlobales` e
   `IBusMensajes`; `Persistence` y `Messaging` las implementan.
2. **Un dueño por dato:** solo `ParticipanteReservas` modifica el inventario local. Las demás sedes guardan copias de
   lectura.
3. **Instantáneas completas:** inventario y estadísticas se difunden enteros; aplicar dos veces el mismo mensaje no
   cambia el resultado.
4. **Red:** matriz de adyacencia, BFS para alcanzabilidad, Dijkstra con montículo mínimo y planificador voraz.
5. **Ordenamientos:** `MergeSort` (estable y O(n log n) en el peor caso) con comparadores encadenados.
6. **Pedidos pendientes e historial:** el historial es el AVL de pedidos por Id (todos los estados) y los pendientes de
   entrega tienen un índice propio, un segundo AVL ordenado por fecha de creación (clave: ticks + Id). Se actualiza al
   confirmar, cancelar y entregar, se reconstruye al cargar y no se guarda aparte en disco, así no hay dos fuentes de
   verdad. No es una `Cola` porque el recorrido de entregas no sigue el orden de llegada: se sacan pedidos del medio y el
   AVL lo hace en O(log n) conservando el orden.

### Limitaciones conocidas

| # | Limitación |
|---|---|
| L-01 | Si no se pudo publicar `ConfirmarReserva` y el pedido se entrega antes de reconectar, la confirmación ya no se reenvía (`RecuperarAsync` solo revisa pedidos `PendienteEntrega`). La sede remota mantiene las unidades reservadas: no hay sobreventa, pero su cantidad no se descuenta. **Se evaluó en la etapa 11 y no se corrigió**: reenviar la confirmación de todo pedido entregado o cancelado en cada reconexión crecería sin límite, y hacerlo bien exige guardar por pedido qué sedes quedaron pendientes de notificar (una bandeja de salida persistida), un cambio de formato en `pedidos.json` y de protocolo que excede esta etapa. |
| L-02 | Si no se pudo publicar `LiberarReserva` de un pedido rechazado, tampoco se reenvía; las reservas no vencen. Mismo motivo que L-01 para no haberla corregido en la etapa 11. |
| L-11 | Dos instancias con el mismo código de sede (un proceso huérfano u otra computadora) se reparten los mensajes de su cola. El sistema no lo impide (los consumidores exclusivos arriesgan la recuperación automática tras un corte de red); lo **detecta y avisa**: advertencia en el log, `otraInstanciaConectada` en `/api/sede`, aviso en el frontend y en `iniciar.ps1`. |
| L-03 | **Resuelta en la etapa 11.** Los pedidos se modificaban en memoria antes de guardarse y, si fallaba la escritura de `pedidos.json`, el cambio quedaba solo en memoria. Ahora, si no se pudo guardar, el pedido vuelve a su estado anterior (`Pedido.CapturarEstado` y `RestaurarEstado`); las entregas se guardan de a uno. Se revierte en vez de trabajar sobre copias porque los servicios, la API y las pruebas comparten las instancias vivas. |
| L-04 | Entregar escribe `pedidos.json` y luego `ventas.json` (no es una sola operación). Una venta faltante se completa al arrancar (`RegistrarVentasFaltantes`). |
| L-05 | Un mensaje cuyo procesamiento falla dos veces se descarta; no hay cola de mensajes muertos. |
| L-06 | No hay autenticación en la API ni cifrado (HTTP y AMQP sin TLS); las credenciales de RabbitMQ por defecto son de desarrollo. Está pensado para una red local de confianza. |
| L-07 | El planificador voraz no garantiza el recorrido total mínimo ni vuelve a la sede. |
| L-08 | No se modela el traslado de mercadería entre sedes (por enunciado se hace antes del despacho, sin tiempo ni costo). Una sede aislada, como Liberia, puede abastecerse de cualquier sede. |
| L-09 | El catálogo global se reconstruye en cada consulta, y las estadísticas viajan completas: ambos crecen con los datos. |
| L-10 | El broker es único; si cae, no se pueden usar existencias de otras sedes hasta que vuelva. |

---

## DI4. Validación

### Cómo se validó

- **Automatizadas (A):** `dotnet test ConviTEC.sln` → **564 de 564 pruebas aprobadas** (ejecutadas en Linux dentro de Docker con el botón "Probar ConviTEC", porque Smart App Control bloquea las DLL en esa PC), 0 fallidas (compilación con
  0 advertencias y 0 errores). La columna cita pruebas representativas como `Clase.Metodo`; están en
  `tests/ConviTEC.Tests/`. Las pruebas entre sedes usan `BusEnMemoria`, no RabbitMQ.
- **Manuales (PM):** ejecutadas en una sola PC con Windows 11, 4 sedes como procesos separados, un RabbitMQ
  3.13 real en un contenedor desechable y datos temporales copiados de la semilla.

### Pruebas manuales

| ID | Procedimiento | Resultado |
|---|---|---|
| PM-01 | Arrancar las 4 sedes y consultar `/api/sede` en cada una. | Aprobada: las 4 conectadas y cada una con datos de todas. |
| PM-02 | Agregar 7 unidades de P001 en SJO y consultar el catálogo en LIB. | Aprobada: LIB vio pasar de 300 a 307. |
| PM-03 | En SJO, pedir 3 P014 (solo en LIM) con destino Cartago. | Aprobada: HTTP 201, aporta LIM y su stock baja de 35 a 32. |
| PM-04 | En LIB, pedir un producto con destino Limón. | Aprobada: HTTP 422; el mensaje indica que solo alcanza Liberia y Cañas. |
| PM-05 | Apagar LIM, pedir P014 desde SJO y volver a encender LIM. | Aprobada: HTTP 422 en 5,1 s por falta de respuesta; al volver, LIM queda con 32 y 0 reservadas. |
| PM-06 | Entregar en SJO y en LIB y consultar los ingresos globales en ALA. | Aprobada: ₡8 100 con los productos de ambas sedes. |
| PM-07 | Detener el broker; en SJO, hacer un pedido local y otro que necesita a LIM. | Aprobada: la API sigue activa; local 201 y remoto 422 por error de comunicación. |
| PM-08 | Levantar de nuevo el broker (contenedor nuevo, sin colas). | Aprobada: las 4 sedes se reconectan solas. |
| PM-09 | Capturar con Edge sin interfaz las pestañas Catálogo global, Entregas y Ventas y estadísticas (vista "Esta sede") de SJO. | Aprobada: se dibujan con datos, el grafo muestra Liberia–Cañas como inalcanzable. No se hizo clic en botones ni en la vista "Global". |
| PM-10 | En un proyecto temporal con la misma configuración del analizador, compilar código con `List<T>`, LINQ y `Array.Sort`. | Aprobada: la compilación falla con RS0030. |
| PM-11 | Dos computadoras en red local, siguiendo el [README](../README.md#ejecutar-en-dos-pcs). | **No ejecutada** (se requieren dos computadoras). |
| PM-12 | Arranque y apagado con los scripts de los botones (`iniciar.ps1` y `detener.ps1`; ejecutados por consola, sin clic de ratón). | Aprobada: ver PM-13 y PM-25. |
| PM-13 | `iniciar.ps1 -Modo Local` con Smart App Control activado (registro `VerifiedAndReputablePolicyState = 1`). | Aprobada: lo detectó, avisó en pantalla y levantó las 4 sedes en contenedores Docker (compilación única); las 4 respondieron y quedaron conectadas. |
| PM-14 | ALA → Heredia con P013 (solo LIB). | Aprobada: HTTP 201, `sedesParticipantes: [LIB]`; LIB bajó de 60 a 57 y ALA no registró P013. |
| PM-15 | ALA → Heredia con P015 (solo SJO), y LIB → Cañas con P015 (stock de SJO). | Aprobada: ambos 201; SJO bajó de 18 a 15 (2 + 1); LIB no suma inventario y la venta queda en la sede receptora. |
| PM-16 | LIB → Limón con P013. | Aprobada: HTTP 422, "Liberia solo puede entregar en su componente: Liberia, Cañas". |
| PM-17 | Catálogo global visto desde otra sede después de PM-14 y PM-15. | Aprobada: desde SJO, P013 mostró LIB = 57; desde LIB, P015 mostró SJO = 15 (descuenta la sede correcta). |
| PM-18 | Salidas diarias: a las 20:01 se consulta `/api/entregas/salidas`; recorrido de ALA con la salida de mañana 11:00; paso a paso de LIB con la de mañana 15:00; salida 12:00; plan con la salida de hoy 15:00. | Aprobada: la próxima fue mañana 11:00 (hora local -06:00); entregas 11:20 (Heredia, 20 min) y 16:05 (Cañas, 65 min); 12:00 → 400 "Las salidas diarias son: 11:00, 15:00"; con hoy 15:00 los 2 pedidos nuevos quedaron fuera (`pendientesPosteriores` = 2). |
| PM-19 | Panel de RabbitMQ con las 4 sedes en Docker. | Aprobada: las 8 colas (`sede.X` y `sede.X.difusion`) con 1 consumidor. |
| PM-20 | L-03: `pedidos.json` de SJO reemplazado por una carpeta (no se puede guardar) y se entrega. | Aprobada: HTTP 500 "el cambio no se aplicó"; el pedido siguió pendiente (y los entregados no cambiaron); al restaurar el archivo, la entrega se completó. |
| PM-21 | Otra instancia de LIB (segundo contenedor con el mismo código). | Aprobada: ambas devolvieron `otraInstanciaConectada: true`, el log advirtió "OTRA INSTANCIA de la sede LIB" y `iniciar.ps1` avisó "LIB tiene 2 consumidores". |
| PM-22 | `iniciar.ps1` con las sedes ya corriendo. | Aprobada: "La sede X ya está corriendo en Docker: no se inicia otra vez" (nunca dos veces la misma sede). |
| PM-23 | Dos PCs simuladas en esta PC: modo Broker con LIB y ALA y, después, modo Sede con SJO y LIM apuntando a la IP de esta PC (192.168.1.117). | Aprobada: 4 de 4 conectadas, un consumidor por cola. **Falta la prueba real con la PC B.** |
| PM-24 | `detener.ps1`. | Aprobada: quitó los 5 contenedores y RabbitMQ; 0 contenedores y 0 puertos 5101-5104/5672 abiertos. |
| PM-25 | Botón "Probar ConviTEC" (`probar.ps1`). | Aprobada: detectó Smart App Control, corrió en Docker y mostró 564 superadas, 0 fallidas. |

### Matriz de trazabilidad

| Req. | Pruebas automatizadas (A) y manuales (PM) | Resultado |
|---|---|---|
| RF-01 | `CargadorRedJsonTests.GrafoRealDelRepositorio_CargaLasQuinceRutasYCuatroSedesSinAdvertencias`, `CargadorRedJsonTests.RutasYSedesInvalidas_SeOmitenConAdvertenciaYElRestoCarga`, `CargadorRedJsonTests.GrafoReal_CadaSedeTieneUbicacionYCoordenadasAproximadasEnCostaRica`, `CargadorRedJsonTests.CoordenadasInvalidas_SeIgnoranConAdvertenciaPeroLaSedeSeConserva`, `SedeTests.CoordenadasFueraDeRango_Lanzan`, `ApiSedeTests.Sede_InformaUbicacionYCoordenadasDeLaLocalYDeLasDemas` | Aprobado |
| RF-02 | `ServicioInventarioTests.AgregarUnidades_PersisteYLasDemasSedesVenElCambio`, `ServicioInventarioTests.RegistrarProductoNuevo_YRechazarCodigosExistentes`, `ApiSedeTests.Agregar_ProductoNuevoConDatos_LoRegistra` | Aprobado |
| RF-03 | `ServicioInventarioTests.CatalogoGlobal_DisponibilidadPorSedeConDatosLocalesYRemotos`, `ApiVariasSedesTests.CatalogoGlobal_MuestraElInventarioDeLaOtraSede`; PM-02, PM-09 | Aprobado |
| RF-04 | `ArbolAVLTests.ClavesTexto_EstiloCodigoProducto_SeOrdenanYBalancean`, `ArbolAVLTests.OperacionesAleatorias_ContrastadasConModeloDeReferencia`, `ServicioInventarioTests.ConsultarInventarioLocal_OrdenadoPorCodigo` | Aprobado |
| RF-05 | `RepositorioSedeJsonTests.Inventario_GuardarYReiniciar_ReconstruyeIgual`, `RepositorioSedeJsonTests.Pedidos_TodosLosEstados_GuardarYReiniciar_ReconstruyeIgual`, `RepositorioSedeJsonTests.Ventas_GuardarYReiniciar_ReconstruyeIgualYEnOrden` | Aprobado |
| RF-06 | `ProcesadorMensajesSedeTests.SincronizarAlArrancar_TodasLasSedesQuedanConLaCopiaDeLasDemas`, `ProcesadorMensajesSedeTests.ActualizacionMasViejaQueLaGuardada_SeIgnora`, `SerializadorMensajesTests.SolicitudReserva_IdaYVuelta_ConservaSobreYPayload`; PM-01, PM-02 | Aprobado |
| RF-07 | `ServicioPedidosTests.EntradaInvalida_ReportaTodosLosErroresSinCrearPedido`, `ServicioPedidosTests.ProductosRepetidos_SeCombinanEnUnaLinea`, `ApiSedeTests.Pedido_Invalido_400ConTodosLosErroresYSinPedido` | Aprobado |
| RF-08 | `PlanificadorAbastecimientoTests.AlcanzaConLoLocal_SoloParticipaLaSedeLocal`, `PlanificadorAbastecimientoTests.Faltante_SeTomaPrimeroDeLaSedeConMasDisponibilidad`, `ServicioPedidosTests.CantidadMayorQueLaLocal_SeParteEntreSedes`, `PlanificadorAbastecimientoTests.TodasLasSedesConDatosPuedenAportar_LaRedNoLimitaElAbastecimiento`, `ServicioPedidosTests.SedeAislada_AbasteceAOtrasSedes_ALAConDestinoHeredia_TomaStockDeLiberia`, `ServicioPedidosTests.DesdeLiberia_SePuedeAbastecerDeSedesDeOtraComponente_YEntregarEnCanas` | Aprobado |
| RF-09 | `CoordinadorReservasTests.TodasAceptan_ReservaEnCadaSedeYConfirmarDescuenta`, `CoordinadorReservasTests.UnaSedeRechaza_ElPedidoFallaYSeLiberanLasDemas`, `ApiVariasSedesTests.PedidoQueNecesitaStockDeLimon_ReservaEnAmbasYSeSincroniza`; PM-03 | Aprobado |
| RF-10 | `ServicioPedidosTests.DestinoInalcanzable_SeRechazaExplicandoLaComponenteYSinReservas`, `ServicioPedidosTests.DesdeLiberia_SoloSePuedeEntregarEnSuComponente`, `ServicioPedidosTests.DesdeLiberia_ConDestinoLimon_SigueRechazadoPorDestinoInalcanzable_AunqueHayaStock`; PM-04 | Aprobado |
| RF-11 | `GrafoDistribucionTests.MatrizDeAdyacencia_EsSimetricaConDiagonalCeroYSinAristaDondeNoHayRuta`, `DijkstraTests.SanJoseALimon_Son180MinutosViaCartagoParaisoTurrialba`, `DijkstraTests.TodosLosPares_CoincidenConFloydWarshall`, `CargadorRedJsonTests.GrafoReal_TieneExactamenteLasQuinceRutasDelEnunciado` | Aprobado |
| RF-12 | `PlanificadorEntregasTests.Greedy_EligeSiempreElDestinoMasCercanoYRecalculaDesdeAhi`, `PlanificadorEntregasTests.PasoAPaso_RepetidoHastaTerminar_CoincideConElRecorridoCompleto`, `ApiSedeTests.Entregas_PasoAPaso_ContinuaDesdeDondeQuedo`; PM-09 | Aprobado |
| RF-20 | `HorarioSalidasTests.AntesDeLas11_LaProximaEsLaDeLas11DeHoy`, `HorarioSalidasTests.EntreLas11YLas15_LaProximaEsLaDeLas15DeHoy`, `HorarioSalidasTests.DespuesDeLas15_LaProximaEsLaDeLas11DelDiaSiguiente`, `ServicioEntregasTests.PedidoCreadoDespuesDeLaSalida_NoEntraYEntraEnLaSiguiente`, `ServicioEntregasTests.PasoAPaso_ConSalidaProgramada_LasFechasDeEntregaSonSalidaMasAcumulado`, `ApiSedeTests.Entregas_ConSalidaElegida_LaFechaDeEntregaEsSalidaMasAcumulado`, `ApiSedeTests.Entregas_SalidaQueNoEsUnaHoraProgramada_400ListandoLasValidas` | Aprobado |
| RF-13 | `ServicioEstadisticasTests.HistorialPedidos_FiltradoPorEstado`, `ServicioEstadisticasTests.Pendientes_SoloPendienteEntrega_LosMasAntiguosPrimero`, `ApiSedeTests.Pedidos_HistorialOrdenablePorFecha`, `RepositorioPendientesTests.LosPendientesSalenPorOrdenDeCreacion_NoPorId`, `RepositorioPendientesTests.SeMantieneAlConfirmarEntregarYCancelar`, `RepositorioPendientesTests.SeReconstruyeAlCargarYNoSeGuardaAparteEnDisco`, `RepositorioPendientesTests.FalloAlEscribir_RevierteElIndiceDePendientes` | Aprobado |
| RF-14 | `ServicioEntregasTests.RecorridoCompleto_EntregaTodoAgrupandoDestinosYPersiste`, `ServicioEstadisticasTests.HistorialVentas_PorDefectoLasMasRecientesPrimero_YAscendenteSiSePide` | Aprobado |
| RF-15 | `ServicioEstadisticasTests.ProductoEstrella_GanaPorIngresosNoPorUnidades`, `ServicioEstadisticasTests.ProductoEstrella_Empate_DevuelveTodosLosEmpatadosPorCodigo`, `ServicioEstadisticasTests.IngresosPorProducto_DeMayorAMenor_EmpateDesempatadoPorCodigo` | Aprobado |
| RF-16 | `ServicioEstadisticasTests.PeoresPedidos_OrdenAscendentePorRendimiento_DevuelveLosNPeores`, `ServicioEstadisticasTests.PeoresPedidos_TiempoCero_FueraDelRankingPeroInformadoAparte` | Aprobado |
| RF-17 | `ServicioEstadisticasGlobalesTests.Ingresos_SumanTodasLasSedesConDesglose`, `ServicioEstadisticasGlobalesTests.Cobertura_IndicaQueSedesTienenDatosYCuandoLlegaron`, `EstadisticasEntreSedesTests.SedeQueArrancaDespues_RecibeLasEstadisticasAlSincronizar`, `ApiVariasSedesTests.EstadisticasGlobales_DosSedesEntregan_CadaUnaVeElRankingCombinado`; PM-06 | Aprobado (la vista "Global" de la interfaz no se probó en navegador) |
| RF-18 | `ApiSedeTests.Frontend_SeSirveEnLaRaiz`, `ApiSedeTests.Sede_InformaLaInstanciaYTodasLasSedesDeLaRed`; PM-09 | Aprobado |
| RF-19 | `ServicioPedidosTests.PedidoAMedioReservar_TrasReinicio_SeCancelaYLiberaSusReservas`, `ServicioPedidosTests.ConfirmacionQueNoSePudoEnviar_SeReenviaAlRecuperar`, `ServicioEntregasTests.RegistrarVentasFaltantes_CompletaLasDePedidosEntregadosSinVenta`, `RepositorioReservasTests.GuardarOperacionReserva_PersisteItemsReservaYMensajeEnUnaEscritura` | Aprobado, con los límites L-01 y L-02 |
| RNF-01 | Compilación de la solución con `BannedApiAnalyzers` (0 errores); PM-10 | Aprobado |
| RNF-02 | Inspección: ningún `.csproj` referencia un motor ni un cliente de base de datos | Aprobado (inspección) |
| RNF-03 | Inspección de las referencias entre proyectos (ver [Vista general](uml.md#1-vista-general)) | Aprobado (inspección) |
| RNF-04 | `BordeApiTests.Argumentos_AtajosSeTraducenAClavesDeConfiguracion`; PM-11 | **Parcial:** la configuración está probada; la ejecución en dos PCs no |
| RNF-05 | `CoordinadorReservasTests.SedeQueNoResponde_SeTrataComoRechazoYAlVolverQuedaSinReserva`, `CoordinadorReservasTests.BrokerCaido_ErrorDeComunicacionYSeLiberaLoLocal`, `SerializadorMensajesTests.MensajesMalFormados_LanzanMensajeMalFormado`; PM-05, PM-07, PM-08 | Aprobado |
| RNF-06 | `ParticipanteReservasTests.Reservar_PedidosConcurrentes_NuncaSobrevendenElMismoStock`, `CoordinadorReservasTests.DosCoordinadoresCompitenPorElMismoStock_SoloUnoLoObtiene`, `CoordinadorReservasTests.EntregasDuplicadas_NoDuplicanEfectos`, `ParticipanteReservasTests.Liberar_SinReserva_DejaLapidaQueRechazaUnaSolicitudTardia` | Aprobado |
| RNF-07 | `RepositorioSedeJsonTests.Guardar_NoDejaArchivosTemporales`, `RepositorioSedeJsonTests.InventarioCorruptoOVacio_SeRespaldaYReinicializaDesdeSemilla`, `RepositorioSedeJsonTests.RegistrosInvalidosDentroDeArchivoValido_SeOmitenSoloEsosYSeConservaElOriginal`, `RepositorioSedeJsonTests.FalloAlEscribir_LanzaErrorPersistenciaYRevierteElCambioEnMemoria` | Aprobado, con el límite L-03 |
| RNF-08 | `ListaEnlazadaTests.ListaVacia_BusquedasDevuelvenResultadosControlados`, `ArbolAVLTests.Insertar_ClaveDuplicada_LanzaYNoModifica`, `GrafoDistribucionTests.VerticeInexistente_LanzaElementoNoEncontrado`, `DijkstraTests.LiberiaASanJose_EsInalcanzableConResultadoExplicito`, `BordeApiTests.Errores_CadaExcepcionTieneSuCodigoHttp` | Aprobado |
| RNF-09 | `ArbolAVLTests.InsercionesAscendentes_ProducenArbolPerfectamenteBalanceado`, `ArbolAVLTests.InsercionesDescendentes_AlturaLogaritmica` | Aprobado: se verifica la altura, que acota el costo; no se midieron tiempos |
| RNF-10 | Las 564 pruebas corren sin RabbitMQ (`BusEnMemoria`) | Aprobado |
| RNF-11 | `BordeApiTests.Errores_InesperadoNoExponeDetallesInternos`, `RepositorioEstadisticasGlobalesJsonTests.CodigoDeSedePeligroso_SeRechaza`, `ApiSedeTests.Pedido_CuerpoMalFormadoOVacio_400`; inspección de `esc()` en `wwwroot/js/app.js` | Aprobado, con el límite L-06 |
| RNF-12 | No aplica (ver DI1) | — |
| RNF-13 | Inspección de dependencias y de la configuración | Argumentado; no se hizo un estudio de costos |
| RNF-14 | `DijkstraTests.SanJoseALimon_Son180MinutosViaCartagoParaisoTurrialba`, `PlanificadorEntregasTests.DestinoRepetido_UnaSolaVisitaConTodosSusPedidos` | Se verifica la reducción de tiempo por tramo; **no se miden emisiones** |
| RNF-15 | Inspección de la arquitectura | Argumentado; no se midió consumo |
| RNF-16 | PM-09 (interfaz en español y colones) | Aprobado |
| RNF-17 | `ServicioPedidosTests.DestinoInalcanzable_SeRechazaExplicandoLaComponenteYSinReservas`, `ParticipanteReservasTests.SinBroker_LaReservaLocalFuncionaIgual`; PM-07 | Aprobado |
| RNF-18 | Las mismas pruebas de RNF-14 y `ServicioPedidosTests.ProductoQueSoloTieneOtraSede_SeReservaYConfirmaEnElla` | Se verifica el mecanismo; **no se cuantifica el efecto ambiental** |

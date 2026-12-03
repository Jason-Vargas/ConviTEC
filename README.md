# ConviTEC

Proyecto del curso **Algoritmos y Estructuras de Datos 1** (TEC, Costa Rica), en C# / .NET 8.

ConviTEC es una cadena de tiendas con varias **sedes** (Liberia, Alajuela, San José y Limón, configurables en
`data/grafo.json`). Cada sede es una instancia de la misma aplicación web (`ConviTEC.Web`: API + frontend), con
sus propios archivos JSON. Las sedes se comunican **solo por RabbitMQ**. Las estructuras de datos y los algoritmos
(listas, pila, cola, AVL, montículo, MergeSort, QuickSort, grafo, BFS y Dijkstra) son propios: las colecciones y
ordenamientos de .NET están prohibidos y el compilador lo hace cumplir. No se usa base de datos.

## Qué hace

- **Inventario y catálogo global:** cada sede administra su inventario y ve la disponibilidad en todas.
- **Pedidos:** se abastecen primero de la sede local y luego de cualquier otra sede con stock (la red solo limita el destino de entrega: Liberia puede abastecerse del inventario global, pero solo entrega en su componente), con reserva en dos fases.
- **Entregas:** rutas más cortas con Dijkstra y planificador voraz, paso a paso o recorrido completo, dibujadas en un
  mapa. Cada sede tiene dos salidas diarias (11:00 y 15:00, configurables en `ConviTEC:SalidasDiarias`); cada recorrido
  corresponde a una salida y solo incluye los pedidos creados antes de esa hora.
- **Ventas y estadísticas:** historial, producto estrella, ingresos y peores pedidos, de la sede o de toda la cadena.
- **Tolerancia a fallos:** si cae el broker o una sede, las demás siguen funcionando y luego se sincronizan.

## Documentación

| Documento | Contenido |
|---|---|
| [`docs/uml.md`](docs/uml.md) | Diagramas de clases por capa, arquitectura y secuencias. |
| [`docs/diseno.md`](docs/diseno.md) | Requerimientos, alternativas, comparativa y validación (DI1–DI4) y limitaciones. |
| [`docs/despliegue.md`](docs/despliegue.md) | Despliegue en varias computadoras, opciones y problemas frecuentes. |
| [`CLAUDE.md`](CLAUDE.md) | Guía técnica y reglas del proyecto. |

## Diagrama general

Dependencia entre capas (de quien usa hacia lo usado):

```mermaid
flowchart TD
    Web["ConviTEC.Web<br/>API + frontend + composición"]
    Persistence["ConviTEC.Persistence<br/>archivos JSON"]
    Messaging["ConviTEC.Messaging<br/>RabbitMQ"]
    Core["ConviTEC.Core<br/>servicios, red, interfaces"]
    Domain["ConviTEC.Domain<br/>entidades"]
    DS["ConviTEC.DataStructures<br/>estructuras y algoritmos propios"]

    Web --> Persistence
    Web --> Messaging
    Web --> Core
    Persistence --> Core
    Messaging --> Core
    Core --> Domain
    Core --> DS
    Domain --> DS
```

Clases principales:

```mermaid
classDiagram
    direction LR
    class IRepositorioSede {
        <<interface>>
    }
    class IBusMensajes {
        <<interface>>
    }
    RepositorioSedeJson ..|> IRepositorioSede
    BusRabbitMq ..|> IBusMensajes
    ServicioPedidos --> CoordinadorReservas
    ServicioPedidos --> IRepositorioSede
    ServicioPedidos --> GrafoDistribucion
    ServicioPedidos ..> Pedido : crea
    CoordinadorReservas --> ParticipanteReservas : sede local
    CoordinadorReservas --> IBusMensajes
    ParticipanteReservas --> IRepositorioSede
    ParticipanteReservas --> IBusMensajes
    ProcesadorMensajesSede --> ParticipanteReservas
    ProcesadorMensajesSede --> IBusMensajes
    ServicioEntregas --> PlanificadorEntregas
    ServicioEntregas --> IRepositorioSede
    PlanificadorEntregas --> GrafoDistribucion
    PlanificadorEntregas ..> Dijkstra
    ServicioEstadisticas --> IRepositorioSede
    ServicioEstadisticasGlobales --> ServicioEstadisticas
```

Los diagramas detallados están en [`docs/uml.md`](docs/uml.md).

## Estructura del repositorio

| Carpeta | Contenido |
|---|---|
| `src/ConviTEC.DataStructures` | Estructuras de datos y ordenamientos propios. |
| `src/ConviTEC.Domain` | Entidades: producto, inventario, reserva, pedido, venta, sede y ruta. |
| `src/ConviTEC.Core` | Servicios, grafo, Dijkstra, planificadores, estadísticas e interfaces. |
| `src/ConviTEC.Persistence` | Repositorios en archivos JSON. |
| `src/ConviTEC.Messaging` | RabbitMQ y serialización de mensajes. |
| `src/ConviTEC.Web` | API REST, configuración y frontend (`wwwroot`). |
| `tests/ConviTEC.Tests` | Pruebas xUnit. |
| `data/` | `grafo.json` y la semilla `seed/`. Las carpetas `data/<CODIGO>/` se generan al ejecutar. |

## Requisitos

- [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0).
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) para RabbitMQ (en dos PCs, solo en la del
  broker). Sin Docker se puede instalar RabbitMQ directamente; ver [`docs/despliegue.md`](docs/despliegue.md).
- Los puertos 5672 y 15672 (RabbitMQ) y 5101–5104 (sedes) libres.

## Configuración

Cada sede lee la sección `ConviTEC` de `src/ConviTEC.Web/appsettings.json`. Se puede sobrescribir con variables de
entorno (`ConviTEC__CodigoSede=LIB`) o argumentos. Atajos:

| Atajo | Clave | Por defecto |
|---|---|---|
| `--sede` | `ConviTEC:CodigoSede` (debe existir en `grafo.json`) | `SJO` |
| `--puerto` | `ConviTEC:PuertoHttp` | el del perfil de lanzamiento |
| `--rabbit` | `ConviTEC:RabbitMQ:Host` | `localhost` |
| `--rabbit-puerto` | `ConviTEC:RabbitMQ:Puerto` | `5672` |
| `--datos` | `ConviTEC:DirectorioDatos` (debe contener `grafo.json` y `seed/`) | `../../data` |

Otras claves: `ConviTEC:PlazoRespuestaSegundos` (5) y `ConviTEC:RabbitMQ:Usuario` / `Clave` (`convitec`, solo para
desarrollo). Las sedes y rutas se editan en `data/grafo.json` y se aplican al reiniciar.

## Compilar y probar

```powershell
dotnet build ConviTEC.sln
dotnet test ConviTEC.sln
```

Las pruebas no necesitan RabbitMQ ni Docker: usan un bus en memoria.

## Ejecutar en una PC

Desde una consola de PowerShell en la carpeta del proyecto:

```powershell
.\run-sedes.ps1 -IniciarRabbit -AbrirNavegador   # RabbitMQ y todas las sedes, una ventana cada una
.\run-sedes.ps1 -Sedes SJO,LIM                   # solo algunas sedes
```

En Linux, macOS o Git Bash:

```bash
./run-sedes.sh --iniciar-rabbit                  # logs en logs/<SEDE>.log; Ctrl+C detiene
./run-sedes.sh SJO LIM
```

Una sola sede, sin scripts:

```powershell
docker compose up -d
dotnet run --project src/ConviTEC.Web -- --sede SJO --puerto 5103
```

| Sede | Dirección |
|---|---|
| LIB | <http://localhost:5101> |
| ALA | <http://localhost:5102> |
| SJO | <http://localhost:5103> |
| LIM | <http://localhost:5104> |
| Panel de RabbitMQ | <http://localhost:15672> (`convitec` / `convitec`) |

Si Windows bloquea el script por la directiva de ejecución:

```powershell
powershell -ExecutionPolicy Bypass -Command ".\run-sedes.ps1 -IniciarRabbit -AbrirNavegador"
```

Para varias sedes con `-Sedes` use `-Command` como arriba, no `-File`: con `-File`, `SJO,LIM` llega como un solo
texto.

## Guía de la defensa con dos PCs, solo con botones

Reparto: **PC A** (la que tiene Smart App Control) corre RabbitMQ y las sedes **LIB** y **ALA**; **PC B** corre **SJO** y
**LIM**. No hay que escribir ningún comando: solo los accesos del escritorio. Ambas PCs deben estar en la misma red y tener la
misma versión del repositorio (`git pull`), con los accesos creados (`crear-accesos.ps1`, una sola vez).

**PC A: doble clic en "Iniciar ConviTEC".**

1. Pregunta *¿Cómo se va a ejecutar ConviTEC?* → escribe **2** (Broker) y Enter.
2. Pregunta *Sedes que correrán en esta PC* → escribe **LIB,ALA** y Enter.
3. El botón avisa que Smart App Control está activado y que las sedes irán en contenedores Docker; abre Docker Desktop
   si hace falta, levanta RabbitMQ, compila las sedes **una sola vez** en un contenedor Linux y las inicia.
4. Muestra las IP de la PC A (por ejemplo `192.168.1.117`): **anótala, la necesita la PC B**. Si la ventana no se abrió
   como administrador, imprime el comando para abrir el puerto 5672 del firewall; para no tener que hacerlo, abre el acceso
   con clic derecho → *Ejecutar como administrador* la primera vez.
5. Abre una pestaña del navegador por sede (LIB y ALA) y espera a la otra PC: mientras falten sedes dice
   *«Faltan por conectarse: SJO, LIM»* y pregunta *Enter = seguir esperando*.

**PC B: doble clic en "Iniciar ConviTEC".**

1. *¿Cómo se va a ejecutar?* → **3** (Sede).
2. *Sedes que correrán en esta PC* → **SJO,LIM**.
3. *IP o nombre de la PC que corre RabbitMQ* → la IP de la PC A (la que mostró el paso 4).
4. El botón comprueba que el RabbitMQ de la PC A responde (si no, explica qué revisar: red, firewall, que la PC A ya haya
   iniciado) y levanta SJO y LIM como procesos normales (o en Docker si esa PC también tuviera Smart App Control).

**Cómo confirmar que las 4 sedes están conectadas.** Al final, el botón de **cualquiera de las dos PCs** muestra:

```
LIB  Liberia   conectada   (desde ...)
ALA  Alajuela  conectada   (desde ...)
SJO  San José  conectada   (desde ...)
LIM  Limón     conectada   (desde ...)
Sedes conectadas: 4 de 4
Todas las sedes de la red están conectadas por RabbitMQ.
Cada cola sede.{CODIGO} tiene un solo consumidor.
```

También se puede ver en el panel de RabbitMQ (`http://<IP de la PC A>:15672`, usuario y clave `convitec`), pestaña *Queues*:
cada `sede.LIB`, `sede.ALA`, `sede.SJO` y `sede.LIM` debe tener **Consumers = 1**. Si alguna tiene 2, hay otra instancia de esa
sede (otro proceso o la otra PC con la misma sede): el botón lo avisa y el encabezado de la interfaz muestra *«Otra instancia
de esta sede está conectada»*. Cada sede debe correr en **una sola** PC.

Para apagar: doble clic en **Detener ConviTEC** en cada PC (cierra procesos y contenedores de sedes y, en la PC A, RabbitMQ).

## Ejecutar en dos PCs desde la consola (alternativa a los botones)

> ⚠️ **Nunca levante la misma sede en dos PCs.** Las dos instancias consumirían las mismas colas (`sede.CODIGO` y
> `sede.CODIGO.difusion`): RabbitMQ repartiría los mensajes entre ellas, cada una con sus propios archivos, y el
> inventario, las reservas y las estadísticas quedarían inconsistentes. Use siempre `-Sedes` en **las dos** PCs; sin
> ese parámetro el script levanta todas.

Ambas PCs deben estar en la misma red y tener **la misma versión del repositorio** (mismo `data/grafo.json`) y el
SDK de .NET 8. Ejemplo: la PC 1 tiene el broker, LIB y ALA; la PC 2 tiene SJO y LIM.

**PC 1 (broker).** Averigüe su IP con `ipconfig` (en el ejemplo, `192.168.1.50`) y abra el puerto de RabbitMQ en
una consola **como administrador**:

```powershell
New-NetFirewallRule -DisplayName "ConviTEC RabbitMQ AMQP" -Direction Inbound -Protocol TCP -LocalPort 5672 -Action Allow
```

Luego, en una consola normal:

```powershell
.\run-sedes.ps1 -IniciarRabbit -Sedes LIB,ALA
```

**PC 2.** Compruebe que llega al broker (`Test-NetConnection 192.168.1.50 -Port 5672`) y ejecute:

```powershell
.\run-sedes.ps1 -Sedes SJO,LIM -RabbitHost 192.168.1.50
```

Los puertos no cambian: cada sede usa 5101 más su posición en `grafo.json` (SJO 5103, LIM 5104).

**Firewall opcional.** Solo si quiere abrir desde una PC la interfaz o el panel que corren en la otra:

```powershell
# En la PC 1: panel de RabbitMQ e interfaz de LIB y ALA
New-NetFirewallRule -DisplayName "ConviTEC RabbitMQ Panel" -Direction Inbound -Protocol TCP -LocalPort 15672 -Action Allow
New-NetFirewallRule -DisplayName "ConviTEC sedes" -Direction Inbound -Protocol TCP -LocalPort 5101,5102 -Action Allow
# En la PC 2: interfaz de SJO y LIM
New-NetFirewallRule -DisplayName "ConviTEC sedes" -Direction Inbound -Protocol TCP -LocalPort 5103,5104 -Action Allow
```

Para verificar, el encabezado de cada interfaz debe mostrar **RabbitMQ conectado** y las 3 sedes restantes
sincronizadas. `run-sedes.ps1` usa el puerto AMQP 5672 del broker. `iniciar.ps1` es para una sola PC: levanta todas
las sedes.

## Arranque con doble clic en Windows

| Script | Qué hace |
|---|---|
| `iniciar.ps1` | Pregunta el modo (**1** Local, **2** Broker, **3** Sede) y las sedes de esta PC. Verifica Docker (abre Docker Desktop si hace falta), levanta RabbitMQ con `docker compose up -d` (Local y Broker), levanta las sedes elegidas, espera a que cada una responda, **verifica en el panel de RabbitMQ qué sedes están conectadas y que cada cola tenga un solo consumidor**, muestra las IP de la PC (Broker) y abre una pestaña por sede. Las sedes corren como procesos de Windows (`run-sedes.ps1`) o, si Smart App Control está activado, en contenedores Docker (ver "Si Smart App Control bloquea las DLL"). |
| `detener.ps1` | Cierra las sedes de ConviTEC (procesos de `src\ConviTEC.Web\bin\` de esta carpeta), quita los contenedores de las sedes y de compilación (etiqueta `convitec.rol`) y ejecuta `docker compose down`. Las colas y los mensajes de RabbitMQ se conservan en su volumen. |
| `probar.ps1` | Botón **Probar ConviTEC**: corre `dotnet test ConviTEC.sln` (dentro de Docker si Smart App Control está activado) y muestra cuántas pruebas pasaron; queda abierto hasta presionar Enter. |
| `crear-accesos.ps1` | Crea en el escritorio los accesos directos **Iniciar ConviTEC**, **Detener ConviTEC** y **Probar ConviTEC**. Cada uno ejecuta `powershell.exe -ExecutionPolicy Bypass -File <ruta absoluta del script>`, con "Iniciar en" = la carpeta del proyecto. |

Cada script muestra en español lo que está haciendo. Si algo falla (Docker no arranca, un puerto ocupado, una
sede que no responde...), la ventana muestra el error y queda abierta hasta presionar Enter. Si todo sale bien,
`iniciar.ps1` se cierra solo a los 15 segundos; las sedes siguen corriendo en sus propias ventanas.

Para crear los accesos directos (una sola vez):

```powershell
powershell -ExecutionPolicy Bypass -File .\crear-accesos.ps1
```

Aparecen en el escritorio **Iniciar ConviTEC** (ícono de "play"), **Detener ConviTEC** (ícono de apagado) y **Probar ConviTEC**. Los
accesos guardan la ruta absoluta del proyecto. Si mueves la carpeta o la copias a otra computadora, vuelve a
ejecutar `crear-accesos.ps1`: calcula las rutas desde su propia ubicación y sobrescribe los accesos. Detecta el
escritorio real, también si está en OneDrive. `-ExecutionPolicy Bypass` solo afecta a ese proceso de PowerShell.

Si las sedes ya estaban corriendo, **Iniciar** no las duplica: solo vuelve a abrir las pestañas. **Detener** cierra
las sedes y detiene RabbitMQ; Docker Desktop queda abierto. Desde consola, `-SinPausa` no espera al final e
`iniciar.ps1 -SinNavegador` no abre pestañas.

## Si Smart App Control bloquea las DLL

**Qué pasa.** Smart App Control (SAC) es una protección de Windows 11 que solo deja ejecutar programas con buena reputación o
firmados. Cuando pasa de *Evaluación* a *Activado*, bloquea las DLL de ConviTEC recién compiladas (no están firmadas) y
aparece el error `0x800711C7` («Una directiva de Control de aplicaciones bloqueó este archivo»): las sedes se cierran al
arrancar y `dotnet test` falla. No es un error del código.

**No hace falta desactivarlo** (y desactivarlo no se puede deshacer sin reinstalar Windows). ConviTEC lo rodea ejecutando
en **contenedores Linux de Docker**, que SAC no controla:

- **Iniciar ConviTEC** lee el registro de Windows (`HKLM\SYSTEM\CurrentControlSet\Control\CI\Policy`,
  `VerifiedAndReputablePolicyState = 1` significa «Activado»). Si está activado, lo avisa en pantalla y levanta las sedes en
  Docker; si no estaba activado pero una sede se cierra con ese error, lo detecta, cierra esos procesos y las levanta en
  Docker automáticamente. Funciona en los tres modos (Local, Broker y Sede).
- **Probar ConviTEC** corre `dotnet test` dentro de Docker cuando SAC está activado.
- Cada sede publica su puerto (LIB 5101, ALA 5102, SJO 5103, LIM 5104), guarda sus archivos en `data/<CODIGO>/` de esta
  carpeta y se compila una sola vez en una copia dentro del contenedor (sin tocar `bin/` ni `obj/` de Windows).
- **Detener ConviTEC** también quita los contenedores.

Requisito: Docker Desktop instalado. La primera vez descarga la imagen `mcr.microsoft.com/dotnet/sdk:8.0` y los paquetes
NuGet (varios minutos); después arranca en segundos. Para forzarlo sin SAC: `iniciar.ps1 -Docker`; para no usarlo:
`-SinDocker`.

## Estadísticas por sede y globales

La pestaña **Ventas y estadísticas** tiene un selector **Esta sede | Global**:

- **Esta sede**: historial de ventas, ingresos, producto estrella y peores pedidos (₡ por minuto de traslado) de la sede.
- **Global**: las mismas métricas sumando **toda la cadena**: producto estrella global, ingresos por producto con el
  aporte de cada sede y peores pedidos con su sede. Una sede nunca lee los archivos de otra: cada sede difunde por
  RabbitMQ una instantánea de sus estadísticas (al conectar, al responder una sincronización y tras cada entrega) y las
  demás guardan una copia en `data/{SEDE}/estadisticas_global.json`. Si una sede **nunca** envió datos, la pantalla lo
  indica ("Sin datos de: LIB"). Si envió y luego se apagó, se usan sus últimas cifras y se muestra la fecha de esa
  actualización.

API: `GET /api/estadisticas/global/producto-estrella`, `/api/estadisticas/global/ingresos-por-producto` y
`/api/estadisticas/global/peores-pedidos?n=5`. La lista completa de rutas está en [`CLAUDE.md`](CLAUDE.md).

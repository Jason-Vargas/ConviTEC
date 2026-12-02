# ConviTEC

Proyecto del curso **Algoritmos y Estructuras de Datos 1** (TEC, Costa Rica), en C# / .NET 8.

ConviTEC es una cadena de tiendas con varias **sedes** (Liberia, Alajuela, San José y Limón, configurables en
`data/grafo.json`). Cada sede es una instancia de la misma aplicación web (`ConviTEC.Web`: API + frontend), con
sus propios archivos JSON. Las sedes se comunican **solo por RabbitMQ**. Todas las estructuras de datos y los
algoritmos (listas, AVL, montículo, MergeSort, Dijkstra...) son propios: las colecciones y ordenamientos de .NET
están prohibidos y el compilador lo hace cumplir.

- Guía técnica del proyecto: [`CLAUDE.md`](CLAUDE.md)
- Despliegue en varias computadoras: [`docs/despliegue.md`](docs/despliegue.md)

## Requisitos

- [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (para RabbitMQ)

## Arranque rápido en Windows

Tres scripts en la raíz del proyecto permiten arrancar y apagar todo con doble clic desde el escritorio:

| Script | Qué hace |
|---|---|
| `iniciar.ps1` | 1) Verifica Docker; si no está corriendo, abre Docker Desktop y espera hasta 2 minutos a que responda. 2) Ejecuta `docker compose up -d` (contenedor `convitec-rabbitmq`). 3) Espera a que RabbitMQ acepte conexiones en el puerto 5672. 4) Compila y levanta las sedes de `data/grafo.json` con `run-sedes.ps1`, una ventana por sede. 5) Espera a que cada sede responda por HTTP y abre una pestaña del navegador por sede. |
| `detener.ps1` | Cierra las sedes de ConviTEC y sus ventanas. Solo toca los procesos que ejecutan `src\ConviTEC.Web\bin\` de esta carpeta, no otros procesos `dotnet` del sistema. Luego ejecuta `docker compose down`. Las colas y los mensajes de RabbitMQ se conservan en su volumen. |
| `crear-accesos.ps1` | Crea en el escritorio los accesos directos **Iniciar ConviTEC** y **Detener ConviTEC**. Cada uno ejecuta `powershell.exe -ExecutionPolicy Bypass -File <ruta absoluta del script>`, con "Iniciar en" = la carpeta del proyecto. |

Cada script muestra en español lo que está haciendo. Si algo falla (Docker no arranca, un puerto ocupado, una
sede que no responde...), la ventana muestra el error y queda abierta hasta presionar Enter. Si todo sale bien,
`iniciar.ps1` se cierra solo a los 15 segundos; las sedes siguen corriendo en sus propias ventanas.

### Crear los accesos directos (una sola vez)

Abre PowerShell en la carpeta del proyecto y ejecuta:

```powershell
powershell -ExecutionPolicy Bypass -File .\crear-accesos.ps1
```

Aparecen en el escritorio **Iniciar ConviTEC** (ícono de "play") y **Detener ConviTEC** (ícono de apagado). Los
accesos guardan la ruta absoluta del proyecto. Si mueves la carpeta o la copias a otra computadora, vuelve a
ejecutar `crear-accesos.ps1`: calcula las rutas desde su propia ubicación y sobrescribe los accesos. Detecta el
escritorio real, también si está en OneDrive.

`-ExecutionPolicy Bypass` solo afecta a ese proceso de PowerShell: no cambia la configuración del sistema y evita
que Windows bloquee los scripts si el proyecto se descargó como `.zip`.

### Uso

- **Iniciar ConviTEC** → abre una pestaña por sede: LIB `http://localhost:5101`, ALA `:5102`, SJO `:5103`,
  LIM `:5104`. El panel de RabbitMQ queda en `http://localhost:15672` (usuario y clave `convitec`).
  Si las sedes ya estaban corriendo, no se duplican: solo se vuelven a abrir las pestañas.
- **Detener ConviTEC** → cierra las sedes y detiene RabbitMQ. Docker Desktop queda abierto.

También se pueden ejecutar desde una consola: `.\iniciar.ps1` y `.\detener.ps1` (con `-SinPausa` no esperan al
final; `iniciar.ps1 -SinNavegador` no abre pestañas).

## Otras formas de arrancar

```bash
docker compose up -d                                          # solo RabbitMQ
.\run-sedes.ps1 -IniciarRabbit -AbrirNavegador                # todas las sedes (Windows), una ventana c/u
./run-sedes.sh --iniciar-rabbit                               # ídem en bash; logs en logs/<SEDE>.log
dotnet run --project src/ConviTEC.Web -- --sede SJO --puerto 5103 --rabbit 192.168.1.50   # una sede
```

## Estadísticas por sede y globales

La pestaña **Ventas y estadísticas** tiene un selector **Esta sede | Global**:

- **Esta sede**: historial de ventas, ingresos, producto estrella y peores pedidos (₡ por minuto de traslado) de la sede.
- **Global**: las mismas métricas sumando **toda la cadena**: producto estrella global, ingresos por producto con el
  aporte de cada sede y peores pedidos con su sede. Una sede nunca lee los archivos de otra: cada sede difunde por
  RabbitMQ una instantánea de sus estadísticas (al conectar, al responder una sincronización y tras cada entrega) y las
  demás guardan una copia en `data/{SEDE}/estadisticas_global.json`. Si una sede está apagada o aún no ha enviado datos,
  la pantalla lo indica ("Sin datos de: LIB") y esas cifras no la incluyen hasta que reaparezca.

API: `GET /api/estadisticas/global/producto-estrella`, `/api/estadisticas/global/ingresos-por-producto` y
`/api/estadisticas/global/peores-pedidos?n=5`.

## Compilar y probar

```bash
dotnet build ConviTEC.sln
dotnet test ConviTEC.sln
```

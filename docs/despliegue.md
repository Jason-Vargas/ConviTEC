# Despliegue de ConviTEC en varias computadoras

Cada sede es la **misma aplicación** (`ConviTEC.Web`) ejecutándose con su propia configuración y sus propios
archivos. Las sedes **solo** se comunican por RabbitMQ, así que lo único que comparten es la dirección del broker.

```
             ┌──────────────────────── PC del broker (192.168.1.50) ────────────────────────┐
             │  docker compose up -d   →  RabbitMQ :5672 (AMQP)  ·  :15672 (panel web)       │
             └──────────────────────────────────▲───────────────────────────────────────────┘
                     │ AMQP 5672                │                        │
      ┌──────────────┴───────┐   ┌──────────────┴───────┐   ┌────────────┴─────────┐
      │ PC 1: sede LIB :5101 │   │ PC 2: sede SJO :5103 │   │ PC 3: sede LIM :5104 │ ...
      │ data/LIB/*.json      │   │ data/SJO/*.json      │   │ data/LIM/*.json      │
      └──────────────────────┘   └──────────────────────┘   └──────────────────────┘
```

## 1. En la PC del broker

1. Instalar **Docker Desktop**.
2. En la carpeta del repositorio:
   ```powershell
   docker compose up -d
   ```
3. Verificar el panel: <http://localhost:15672> (usuario `convitec`, clave `convitec`).
4. Averiguar la IP de la PC en la red local:
   ```powershell
   ipconfig   # buscar "Dirección IPv4", p. ej. 192.168.1.50
   ```
5. Abrir el puerto AMQP en el firewall de Windows (PowerShell **como administrador**):
   ```powershell
   New-NetFirewallRule -DisplayName "ConviTEC RabbitMQ AMQP" -Direction Inbound -Protocol TCP -LocalPort 5672 -Action Allow
   New-NetFirewallRule -DisplayName "ConviTEC RabbitMQ Panel" -Direction Inbound -Protocol TCP -LocalPort 15672 -Action Allow
   ```

> **Sin Docker**: instalar Erlang y RabbitMQ para Windows y luego:
> ```powershell
> rabbitmq-plugins enable rabbitmq_management
> rabbitmqctl add_user convitec convitec
> rabbitmqctl set_permissions -p / convitec ".*" ".*" ".*"
> ```

## 2. En cada PC de sede

Requisitos: **SDK de .NET 8** y una copia del repositorio (trae `data/grafo.json` y la semilla `data/seed/`).

Se arranca indicando **el código de la sede**, **el puerto HTTP** y **la IP del broker**:

```powershell
dotnet run --project src/ConviTEC.Web -- `
  --ConviTEC:CodigoSede=LIB `
  --ConviTEC:PuertoHttp=5101 `
  --ConviTEC:RabbitMQ:Host=192.168.1.50
```

Lo mismo con variables de entorno (útil para scripts):

```powershell
$env:ConviTEC__CodigoSede = "LIB"
$env:ConviTEC__PuertoHttp = "5101"
$env:ConviTEC__RabbitMQ__Host = "192.168.1.50"
dotnet run --project src/ConviTEC.Web
```

Con `PuertoHttp` la sede escucha en `http://0.0.0.0:<puerto>`, es decir, también es accesible desde otras
computadoras. Para abrir la interfaz web de una sede desde otra PC, permita ese puerto en su firewall:

```powershell
New-NetFirewallRule -DisplayName "ConviTEC sede" -Direction Inbound -Protocol TCP -LocalPort 5101 -Action Allow
```

### Todas las opciones

| Clave (`--ConviTEC:...` o `ConviTEC__...`) | Por defecto | Descripción |
|---|---|---|
| `CodigoSede` | `SJO` | Código de la sede; debe existir en `data/grafo.json`. |
| `PuertoHttp` | (perfil de lanzamiento) | Puerto HTTP; escucha en todas las interfaces. |
| `DirectorioDatos` | `../../data` | Raíz de datos (relativa a `src/ConviTEC.Web`). La sede usa `{raíz}/{CODIGO}/`. |
| `PlazoRespuestaSegundos` | `5` | Espera máxima por la respuesta de cada sede a una reserva. |
| `RabbitMQ:Host` | `localhost` | IP o nombre de la PC del broker. |
| `RabbitMQ:Puerto` | `5672` | Puerto AMQP. |
| `RabbitMQ:Usuario` / `RabbitMQ:Clave` | `convitec` / `convitec` | Credenciales. |
| `RabbitMQ:SegundosEntreReintentos` | `5` | Espera entre intentos de conexión. |

## 3. Verificar

- `http://<ip-de-la-sede>:<puerto>/api/salud` debe mostrar `"rabbitMq": { "conectado": true }` y, en
  `sedesRemotas`, las demás sedes encendidas (se sincronizan solas al arrancar).
- En el panel de RabbitMQ (pestaña **Queues**) aparecen `sede.LIB`, `sede.LIB.difusion`, etc.

## 4. Topología de RabbitMQ

| Elemento | Tipo | Uso |
|---|---|---|
| `convitec.directo` | exchange *direct* | Mensajes dirigidos; routing key = código de sede. |
| `sede.{CODIGO}` | cola durable | Solicitudes, respuestas y confirmaciones o liberaciones de reservas para esa sede. |
| `convitec.broadcast` | exchange *fanout* | Actualizaciones de inventario y solicitudes de sincronización. |
| `sede.{CODIGO}.difusion` | cola durable | Copia de cada difusión para esa sede. |

Las colas son durables y los mensajes persistentes: si una sede está apagada, sus mensajes la esperan y los
procesa al volver (en orden). Si el broker se cae, las sedes siguen atendiendo su API y se reconectan solas.

## 5. Problemas frecuentes

| Síntoma en el log | Causa probable | Solución |
|---|---|---|
| `None of the specified endpoints were reachable` | IP incorrecta, broker apagado o firewall | Probar `Test-NetConnection 192.168.1.50 -Port 5672`; revisar el paso 1.5. |
| `ACCESS_REFUSED` / `access refused` | Usuario `guest` o credenciales incorrectas | Usar `convitec`/`convitec` (o el usuario que creó). |
| `La sede 'XYZ' no está declarada` | `CodigoSede` mal escrito | Usar un código de `data/grafo.json` (LIB, ALA, SJO, LIM). |
| `address already in use` | El puerto HTTP ya está ocupado | Cambiar `PuertoHttp`. |
| La sede no ve a las demás en `sedesRemotas` | Están en otro broker o apagadas | Revisar que todas apunten a la misma IP de broker. |

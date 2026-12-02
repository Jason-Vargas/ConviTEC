<#
.SYNOPSIS
  Arranca TODO ConviTEC en esta computadora: Docker, RabbitMQ y las sedes, y abre una pestaña del navegador por sede.

.DESCRIPTION
  Pensado para doble clic (acceso directo "Iniciar ConviTEC", ver crear-accesos.ps1):
    1. Docker: si el engine no responde, abre Docker Desktop y espera (máximo 2 minutos).
    2. docker compose up -d   (contenedor convitec-rabbitmq de docker-compose.yml).
    3. Espera a que RabbitMQ acepte conexiones AMQP en el puerto 5672 (máximo 2 minutos).
    4. Levanta las sedes de data/grafo.json con run-sedes.ps1 (una ventana por sede, puertos 5101, 5102, ...).
    5. Espera a que cada sede responda GET /api/sede y abre el navegador.
  Si algo falla, muestra el error y deja la ventana abierta hasta presionar Enter.
  Si se ejecuta dos veces, las sedes que ya corren no se duplican (run-sedes.ps1 detecta el puerto ocupado).

.PARAMETER SinPausa
  No espera al final (para ejecutarlo desde otra consola o en pruebas automáticas).

.PARAMETER SinNavegador
  No abre el navegador al terminar.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\iniciar.ps1
#>
[CmdletBinding()]
param(
    [switch]$SinPausa,
    [switch]$SinNavegador
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"   # Sin barras de progreso de Invoke-RestMethod (y más rápido en PS 5.1).
Set-Location -LiteralPath $PSScriptRoot    # Un acceso directo puede arrancar en cualquier carpeta.
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8; $Host.UI.RawUI.WindowTitle = "Iniciar ConviTEC" } catch { }

$PuertoAmqp = 5672            # docker-compose.yml: "5672:5672"
$PuertoPanel = 15672          # docker-compose.yml: "15672:15672"
$LimiteDockerSegundos = 120
$LimiteRabbitSegundos = 120
$LimiteSedesSegundos = 90

function Write-Paso([string]$texto) { Write-Host ""; Write-Host "==> $texto" -ForegroundColor Cyan }
function Write-Bien([string]$texto) { Write-Host "    $texto" -ForegroundColor Green }
function Write-Nota([string]$texto) { Write-Host "    $texto" -ForegroundColor Yellow }

# Ruta del cliente docker: el del PATH o el que instala Docker Desktop (por si el PATH aún no se actualizó).
function Get-Docker {
    $comando = Get-Command docker -ErrorAction SilentlyContinue
    if ($comando) { return $comando.Source }
    $instalado = Join-Path $env:ProgramFiles "Docker\Docker\resources\bin\docker.exe"
    if (Test-Path -LiteralPath $instalado) { return $instalado }
    return $null
}

# "docker info" devuelve 0 solo si el engine responde. En PS 5.1 la salida de error de un programa externo con
# ErrorActionPreference = Stop se vuelve una excepción, por eso se baja a Continue mientras corre.
function Test-DockerEngine([string]$docker) {
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try { $null | & $docker info *> $null; return ($LASTEXITCODE -eq 0) }
    catch { return $false }
    finally { $ErrorActionPreference = $anterior }
}

# Un puerto publicado por Docker acepta TCP aunque RabbitMQ todavía no esté escuchando dentro del contenedor.
# Por eso se envía el encabezado del protocolo AMQP 0-9-1: el broker listo responde con una trama de método
# (primer byte = 1, Connection.Start). Luego se cierra sin autenticarse (el broker solo registra un aviso).
function Test-RabbitListo([string]$equipo, [int]$puerto) {
    $cliente = New-Object System.Net.Sockets.TcpClient
    try {
        $intento = $cliente.BeginConnect($equipo, $puerto, $null, $null)
        if (-not $intento.AsyncWaitHandle.WaitOne(2000) -or -not $cliente.Connected) { return $false }
        $cliente.EndConnect($intento)
        $flujo = $cliente.GetStream()
        $flujo.ReadTimeout = 3000
        $encabezado = [byte[]](0x41, 0x4D, 0x51, 0x50, 0, 0, 9, 1)   # "AMQP" 0 0 9 1
        $flujo.Write($encabezado, 0, $encabezado.Length)
        return ($flujo.ReadByte() -eq 1)
    } catch {
        return $false
    } finally {
        $cliente.Close()
    }
}

# ¿Sigue vivo el proceso de la sede que lanzó run-sedes.ps1? (dotnet "<proyecto>\src\ConviTEC.Web\bin\...dll" --sede X)
# Si murió al arrancar no tiene sentido esperar el plazo completo. Mismo criterio que detener.ps1.
$carpetaBin = (Join-Path $PSScriptRoot "src\ConviTEC.Web\bin\").ToLowerInvariant()
function Test-SedeViva([string]$codigo) {
    foreach ($proceso in @(Get-CimInstance Win32_Process -Filter "Name='dotnet.exe' OR Name='ConviTEC.Web.exe'")) {
        $comando = ("$($proceso.CommandLine)" -replace '/', '\').ToLowerInvariant()
        if ($comando.Contains($carpetaBin) -and $comando -match "--sede[ =]+'?$codigo\b") { return $true }
    }
    return $false
}

# GET /api/sede de una sede; $null si todavía no responde.
function Get-InfoSede([string]$url) {
    try { return Invoke-RestMethod -Uri "$url/api/sede" -TimeoutSec 3 -UseBasicParsing }
    catch { return $null }
}

$codigoSalida = 0
try {
    Write-Host "ConviTEC - arranque completo ($PSScriptRoot)" -ForegroundColor White

    # ------------------------------------------------------------------ requisitos
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw "No se encontró el SDK de .NET 8 (comando 'dotnet'). Instálalo desde https://dotnet.microsoft.com/download/dotnet/8.0 y vuelve a intentarlo."
    }

    # ------------------------------------------------------------------ 1. Docker
    Write-Paso "Paso 1/5: verificando que Docker esté corriendo..."
    $docker = Get-Docker
    if (-not $docker) {
        throw "No se encontró Docker. Instala Docker Desktop (https://www.docker.com/products/docker-desktop/) y vuelve a intentarlo."
    }
    if (Test-DockerEngine $docker) {
        Write-Bien "Docker ya estaba corriendo."
    } else {
        $dockerDesktop = Join-Path $env:ProgramFiles "Docker\Docker\Docker Desktop.exe"
        if (-not (Test-Path -LiteralPath $dockerDesktop)) {
            throw "Docker no está corriendo y no se encontró '$dockerDesktop'. Abre Docker Desktop manualmente y vuelve a intentarlo."
        }
        if (Get-Process -Name "Docker Desktop" -ErrorAction SilentlyContinue) {
            Write-Nota "Docker Desktop está abierto pero su engine todavía no responde; esperando..."
        } else {
            Write-Nota "Docker no está corriendo: abriendo Docker Desktop..."
            Start-Process -FilePath $dockerDesktop | Out-Null
        }
        Write-Host "    Esperando al engine de Docker (máximo $LimiteDockerSegundos s)" -NoNewline
        $reloj = [Diagnostics.Stopwatch]::StartNew()
        while (-not (Test-DockerEngine $docker)) {
            if ($reloj.Elapsed.TotalSeconds -ge $LimiteDockerSegundos) {
                Write-Host ""
                throw "Docker no respondió en $LimiteDockerSegundos segundos. Abre Docker Desktop, espera a que indique 'Engine running' (acepta cualquier aviso que muestre) y vuelve a ejecutar este script."
            }
            Write-Host "." -NoNewline
            Start-Sleep -Seconds 3
        }
        Write-Host ""
        Write-Bien "Docker respondió después de $([int]$reloj.Elapsed.TotalSeconds) s."
    }

    # ------------------------------------------------------------------ 2. RabbitMQ (docker compose)
    Write-Paso "Paso 2/5: levantando RabbitMQ (docker compose up -d)..."
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"   # docker compose escribe su progreso en la salida de error.
    # "$null |": docker recibe una entrada vacía y no toca la consola (si no, deja datos que "contestan" el Read-Host final).
    $null | & $docker compose -f (Join-Path $PSScriptRoot "docker-compose.yml") up -d | Out-Host
    $codigoCompose = $LASTEXITCODE
    $ErrorActionPreference = $anterior
    if ($codigoCompose -ne 0) {
        throw "docker compose up -d falló (código $codigoCompose). Revisa el mensaje de arriba; si los puertos $PuertoAmqp o $PuertoPanel están ocupados, detén el otro RabbitMQ."
    }
    Write-Bien "Contenedor convitec-rabbitmq en marcha."

    # ------------------------------------------------------------------ 3. Esperar a RabbitMQ
    Write-Paso "Paso 3/5: esperando a que RabbitMQ acepte conexiones en el puerto $PuertoAmqp..."
    Write-Host "    (la primera vez puede tardar más)" -NoNewline
    $reloj = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-RabbitListo "localhost" $PuertoAmqp)) {
        if ($reloj.Elapsed.TotalSeconds -ge $LimiteRabbitSegundos) {
            Write-Host ""
            throw "RabbitMQ no respondió en $LimiteRabbitSegundos segundos. Revisa sus logs con: docker compose logs rabbitmq"
        }
        Write-Host "." -NoNewline
        Start-Sleep -Seconds 2
    }
    Write-Host ""
    Write-Bien "RabbitMQ listo. Panel: http://localhost:$PuertoPanel (convitec / convitec)"

    # ------------------------------------------------------------------ 4. Sedes (run-sedes.ps1)
    Write-Paso "Paso 4/5: compilando y levantando las sedes (run-sedes.ps1)..."
    $sedes = @(& (Join-Path $PSScriptRoot "run-sedes.ps1") -PassThru)
    if ($sedes.Count -eq 0) { throw "run-sedes.ps1 no levantó ninguna sede." }

    # ------------------------------------------------------------------ 5. Esperar a cada sede y abrir el navegador
    Write-Paso "Paso 5/5: esperando a que cada sede responda por HTTP (máximo $LimiteSedesSegundos s)..."
    $pendientes = $sedes
    $sinRabbit = @()
    $reloj = [Diagnostics.Stopwatch]::StartNew()
    while ($pendientes.Count -gt 0) {
        $siguenPendientes = @()
        foreach ($sede in $pendientes) {
            $info = Get-InfoSede $sede.Url
            if ($null -eq $info) {
                $siguenPendientes += $sede
            } elseif ($info.codigo -ne $sede.Sede) {
                throw "El puerto $($sede.Puerto) responde, pero es la sede '$($info.codigo)' y no $($sede.Sede). Ejecuta 'Detener ConviTEC' y vuelve a iniciar."
            } else {
                Write-Bien "$($sede.Sede) - $($sede.Nombre) responde en $($sede.Url)"
                if (-not $info.rabbitMqConectado) { $sinRabbit += $sede }
            }
        }
        $pendientes = $siguenPendientes
        if ($pendientes.Count -eq 0) { break }
        # Tras unos segundos (lo que tarda en abrirse cada ventana), una sede recién iniciada sin proceso = se cayó.
        if ($reloj.Elapsed.TotalSeconds -ge 8) {
            $caidas = @($pendientes | Where-Object { $_.Estado -eq "Iniciada" -and -not (Test-SedeViva $_.Sede) })
            if ($caidas.Count -gt 0) {
                $lista = ($caidas | ForEach-Object { $_.Sede }) -join ", "
                throw "La(s) sede(s) $lista se cerraron al arrancar. Su ventana muestra el error (queda abierta); corrígelo, ejecuta 'Detener ConviTEC' y vuelve a iniciar."
            }
        }
        if ($reloj.Elapsed.TotalSeconds -ge $LimiteSedesSegundos) {
            $lista = ($pendientes | ForEach-Object { "$($_.Sede) ($($_.Url))" }) -join ", "
            throw "Estas sedes no respondieron en $LimiteSedesSegundos segundos: $lista. Revisa la ventana de cada una para ver el error (o si otro programa ocupa su puerto)."
        }
        Start-Sleep -Seconds 2
    }

    # Las sedes se conectan a RabbitMQ en segundo plano: se les da un momento antes de avisar.
    $reloj = [Diagnostics.Stopwatch]::StartNew()
    while ($sinRabbit.Count -gt 0 -and $reloj.Elapsed.TotalSeconds -lt 20) {
        Start-Sleep -Seconds 2
        $sinRabbit = @($sinRabbit | Where-Object { $i = Get-InfoSede $_.Url; -not ($i -and $i.rabbitMqConectado) })
    }
    foreach ($sede in $sinRabbit) {
        Write-Nota "$($sede.Sede) todavía no se conecta a RabbitMQ; lo reintenta sola cada pocos segundos."
    }

    if (-not $SinNavegador) {
        Write-Host ""
        Write-Host "Abriendo el navegador (una pestaña por sede)..." -ForegroundColor Cyan
        foreach ($sede in $sedes) {
            Start-Process $sede.Url
            Start-Sleep -Milliseconds 400   # Mantiene las pestañas en el orden del grafo.
        }
    }

    Write-Host ""
    Write-Host "ConviTEC está corriendo:" -ForegroundColor Green
    foreach ($sede in $sedes) { Write-Host ("    {0,-4} {1,-10} {2}" -f $sede.Sede, $sede.Nombre, $sede.Url) }
    Write-Host "    Panel de RabbitMQ: http://localhost:$PuertoPanel (convitec / convitec)"
    Write-Host "Para apagar todo use el acceso 'Detener ConviTEC' (o .\detener.ps1)."
} catch {
    $codigoSalida = 1
    Write-Host ""
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "No se completó el arranque. Corrige el problema y vuelve a ejecutar 'Iniciar ConviTEC'." -ForegroundColor Red
}

if (-not $SinPausa) {
    if ($codigoSalida -ne 0) {
        try { $Host.UI.RawUI.FlushInputBuffer() } catch { }   # Descarta teclas o datos pendientes: que espere de verdad.
        Read-Host "Presiona Enter para cerrar" | Out-Null
    } else {
        Write-Host ""
        Write-Host "Esta ventana se cierra en 15 segundos (las sedes siguen corriendo en sus ventanas)."
        Start-Sleep -Seconds 15
    }
}
exit $codigoSalida

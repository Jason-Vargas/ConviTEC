<#
.SYNOPSIS
  Levanta varias sedes de ConviTEC en esta computadora, cada una en su propia ventana y con su propio puerto.

.DESCRIPTION
  Las sedes se leen de data/grafo.json (no hay sedes quemadas): por defecto se levantan todas, en el orden del
  archivo, con puertos consecutivos desde -PuertoInicial (LIB 5101, ALA 5102, SJO 5103, LIM 5104).
  Compila una sola vez y ejecuta la DLL de cada sede (así no compilan cuatro procesos a la vez).
  Cada sede guarda sus datos en data/<CODIGO>/ y se comunica con las demás SOLO por RabbitMQ.

.PARAMETER Sedes
  Códigos de las sedes a levantar (por defecto, todas las de data/grafo.json). Ej.: -Sedes SJO,LIM

.PARAMETER PuertoInicial
  Puerto HTTP de la primera sede del grafo; cada sede usa PuertoInicial + su posición en grafo.json.

.PARAMETER RabbitHost
  Host o IP del broker RabbitMQ (por defecto localhost).

.PARAMETER IniciarRabbit
  Ejecuta "docker compose up -d" antes de levantar las sedes.

.PARAMETER AbrirNavegador
  Abre la interfaz web de cada sede al terminar.

.PARAMETER SinCompilar
  No compila (usa la última compilación).

.PARAMETER PassThru
  Además de la tabla, devuelve un objeto por sede (Sede, Nombre, Puerto, Url, Estado) para otros scripts (iniciar.ps1).
  Estado es "Iniciada" o "YaCorriendo" (su puerto ya estaba ocupado y no se abrió otra ventana).

.EXAMPLE
  .\run-sedes.ps1 -IniciarRabbit -AbrirNavegador

.EXAMPLE
  .\run-sedes.ps1 -Sedes SJO,LIM -RabbitHost 192.168.1.50
#>
[CmdletBinding()]
param(
    [string[]]$Sedes,
    [int]$PuertoInicial = 5101,
    [string]$RabbitHost = "localhost",
    [switch]$IniciarRabbit,
    [switch]$AbrirNavegador,
    [switch]$SinCompilar,
    [switch]$PassThru
)

$ErrorActionPreference = "Stop"
$raiz = $PSScriptRoot
$proyecto = Join-Path $raiz "src/ConviTEC.Web"
$dll = Join-Path $proyecto "bin/Debug/net8.0/ConviTEC.Web.dll"
$archivoGrafo = Join-Path $raiz "data/grafo.json"

# ---------------------------------------------------------------- sedes desde grafo.json
if (-not (Test-Path $archivoGrafo)) { throw "No se encontró $archivoGrafo." }
$grafo = Get-Content -Raw -Encoding UTF8 $archivoGrafo | ConvertFrom-Json
$declaradas = @($grafo.sedes)
if ($declaradas.Count -eq 0) { throw "data/grafo.json no declara ninguna sede." }

$seleccion = @()
if ($Sedes) {
    foreach ($codigo in $Sedes) {
        $encontrada = $declaradas | Where-Object { $_.codigo -eq $codigo.Trim().ToUpperInvariant() }
        if (-not $encontrada) {
            throw "La sede '$codigo' no está en data/grafo.json. Disponibles: $(($declaradas | ForEach-Object { $_.codigo }) -join ', ')."
        }
        $seleccion += $encontrada
    }
} else {
    $seleccion = $declaradas
}

# ---------------------------------------------------------------- RabbitMQ
if ($IniciarRabbit) {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw "No se encontró docker. Instale Docker Desktop o inicie RabbitMQ manualmente." }
    Write-Host "Iniciando RabbitMQ (docker compose up -d)..." -ForegroundColor Cyan
    docker compose -f (Join-Path $raiz "docker-compose.yml") up -d | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "docker compose falló." }
}

function Test-PuertoAbierto([string]$equipo, [int]$puerto, [int]$milisegundos = 1500) {
    try {
        $cliente = New-Object System.Net.Sockets.TcpClient
        $intento = $cliente.BeginConnect($equipo, $puerto, $null, $null)
        $abierto = $intento.AsyncWaitHandle.WaitOne($milisegundos) -and $cliente.Connected
        $cliente.Close()
        return $abierto
    } catch { return $false }
}

if (-not (Test-PuertoAbierto $RabbitHost 5672)) {
    Write-Warning "No se pudo conectar a RabbitMQ en ${RabbitHost}:5672. Las sedes arrancan igual y se conectan solas cuando el broker esté disponible (use -IniciarRabbit o 'docker compose up -d')."
}

# ---------------------------------------------------------------- compilación (una sola vez)
if (-not $SinCompilar) {
    Write-Host "Compilando ConviTEC.Web..." -ForegroundColor Cyan
    dotnet build $proyecto -c Debug --nologo -v quiet | Out-Host   # Out-Host: no mezclar con la salida de -PassThru.
    if ($LASTEXITCODE -ne 0) { throw "La compilación falló." }
}
if (-not (Test-Path $dll)) { throw "No existe $dll. Ejecute sin -SinCompilar." }

# ---------------------------------------------------------------- una ventana por sede
$shell = (Get-Process -Id $PID).Path   # powershell.exe o pwsh.exe, el mismo que ejecuta este script.
$levantadas = @()
foreach ($sede in $seleccion) {
    $posicion = [array]::IndexOf(@($declaradas | ForEach-Object { $_.codigo }), $sede.codigo)
    $puerto = $PuertoInicial + $posicion
    $url = "http://localhost:$puerto"
    if (Test-PuertoAbierto "localhost" $puerto 500) {
        # Doble arranque: no se abre otra ventana que fallaría con "dirección en uso".
        Write-Warning "El puerto $puerto ya está en uso: se asume que la sede $($sede.codigo) ya está corriendo y no se inicia otra vez."
        $levantadas += [pscustomobject]@{ Sede = $sede.codigo; Nombre = $sede.nombre; Puerto = $puerto; Url = $url; Estado = "YaCorriendo" }
        continue
    }
    $titulo = "ConviTEC $($sede.codigo) - $($sede.nombre) :$puerto"
    # Consola en UTF-8 (tildes en los logs) y título de la ventana; si no hay consola visible, se ignora.
    $comando = "try { [Console]::OutputEncoding = [Text.Encoding]::UTF8; `$Host.UI.RawUI.WindowTitle = '$titulo' } catch { }; " +
               "dotnet '$dll' --contentRoot '$proyecto' --sede $($sede.codigo) --puerto $puerto --rabbit $RabbitHost"
    Start-Process -FilePath $shell -ArgumentList @("-NoExit", "-Command", $comando) -WorkingDirectory $raiz | Out-Null
    $levantadas += [pscustomobject]@{ Sede = $sede.codigo; Nombre = $sede.nombre; Puerto = $puerto; Url = $url; Estado = "Iniciada" }
}

Write-Host ""
Write-Host "Sedes iniciadas (cada una en su ventana; ciérrela para detenerla):" -ForegroundColor Green
$levantadas | Format-Table -AutoSize | Out-String | Write-Host
Write-Host "Panel de RabbitMQ: http://${RabbitHost}:15672 (convitec / convitec)"

if ($AbrirNavegador) {
    Start-Sleep -Seconds 4
    foreach ($s in $levantadas) { Start-Process $s.Url }
}

if ($PassThru) { $levantadas }

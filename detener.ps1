<#
.SYNOPSIS
  Apaga TODO ConviTEC en esta computadora: cierra las sedes y detiene RabbitMQ (docker compose down).

.DESCRIPTION
  Pensado para doble clic (acceso directo "Detener ConviTEC", ver crear-accesos.ps1).
  Solo cierra procesos de ESTE proyecto: los que ejecutan algo dentro de <proyecto>\src\ConviTEC.Web\bin\
  (la DLL que lanza run-sedes.ps1/run-sedes.sh o el ConviTEC.Web.exe de "dotnet run") y las ventanas de PowerShell
  que abrió run-sedes.ps1 para ellos. Otros procesos dotnet del sistema (Visual Studio, compilaciones, pruebas,
  otros proyectos) no se tocan.
  Cerrar una sede de golpe es seguro: cada cambio se guarda al momento con escritura atómica (archivo temporal +
  renombrar) y los mensajes de RabbitMQ sin confirmar vuelven a la cola.
  "docker compose down" conserva el volumen de RabbitMQ (colas durables y mensajes pendientes).

.PARAMETER SinPausa
  No espera Enter al final (para ejecutarlo desde otra consola o en pruebas automáticas).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\detener.ps1
#>
[CmdletBinding()]
param(
    [switch]$SinPausa
)

$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8; $Host.UI.RawUI.WindowTitle = "Detener ConviTEC" } catch { }

function Write-Paso([string]$texto) { Write-Host ""; Write-Host "==> $texto" -ForegroundColor Cyan }
function Write-Bien([string]$texto) { Write-Host "    $texto" -ForegroundColor Green }
function Write-Nota([string]$texto) { Write-Host "    $texto" -ForegroundColor Yellow }

. (Join-Path $PSScriptRoot "lib-convitec.ps1")   # Get-Docker, Test-DockerEngine y utilidades de las sedes en Docker.

# ¿El texto (línea de comandos o ruta del ejecutable) apunta a la carpeta bin de ConviTEC.Web de ESTE proyecto?
# run-sedes.ps1 arma rutas con '/' y '\' mezcladas, por eso se normalizan antes de comparar.
$carpetaBin = (Join-Path $PSScriptRoot "src\ConviTEC.Web\bin\").ToLowerInvariant()
function Test-EsDeConviTEC([string]$texto) {
    if ([string]::IsNullOrEmpty($texto)) { return $false }
    return ($texto -replace '/', '\').ToLowerInvariant().Contains($carpetaBin)
}

$codigoSalida = 0
try {
    Write-Host "ConviTEC - apagado completo ($PSScriptRoot)" -ForegroundColor White

    # ------------------------------------------------------------------ 1. Sedes
    Write-Paso "Paso 1/3: cerrando las sedes de ConviTEC (procesos de Windows)..."
    $procesos = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID })
    $servidores = @($procesos | Where-Object {
        ($_.Name -ieq "dotnet.exe" -and (Test-EsDeConviTEC $_.CommandLine)) -or
        ($_.Name -ieq "ConviTEC.Web.exe" -and (Test-EsDeConviTEC $_.ExecutablePath))
    })
    $ventanas = @($procesos | Where-Object {
        ($_.Name -ieq "powershell.exe" -or $_.Name -ieq "pwsh.exe") -and
        (Test-EsDeConviTEC $_.CommandLine) -and $_.CommandLine -match "--sede"
    })

    if ($servidores.Count -eq 0 -and $ventanas.Count -eq 0) {
        Write-Bien "No había sedes de ConviTEC corriendo."
    } else {
        foreach ($proceso in $servidores) {
            $sede = if ($proceso.CommandLine -match "--sede[ =]+'?(\w+)") { $Matches[1].ToUpperInvariant() } else { "?" }
            try {
                Stop-Process -Id $proceso.ProcessId -Force
                Write-Bien "Sede $sede cerrada (proceso $($proceso.ProcessId))."
            } catch {
                Write-Nota "La sede $sede (proceso $($proceso.ProcessId)) ya se había cerrado."
            }
        }
        # Las ventanas se abrieron con -NoExit: quedarían abiertas sin la sede.
        foreach ($proceso in $ventanas) {
            try { Stop-Process -Id $proceso.ProcessId -Force } catch { }
        }
        if ($ventanas.Count -gt 0) { Write-Bien "$($ventanas.Count) ventana(s) de sede cerrada(s)." }

        $ids = @($servidores + $ventanas | ForEach-Object { $_.ProcessId })
        Wait-Process -Id $ids -Timeout 10 -ErrorAction SilentlyContinue
        # Un proceso ya terminado puede seguir "visible" un momento si quien lo lanzó conserva su identificador: solo cuenta
        # como abierto si no ha terminado (HasExited).
        $siguen = @($ids | Where-Object { $p = Get-Process -Id $_ -ErrorAction SilentlyContinue; $null -ne $p -and -not $p.HasExited })
        if ($siguen.Count -gt 0) { throw "No se pudieron cerrar los procesos $($siguen -join ', '). Ciérralos desde el Administrador de tareas." }
    }

    # ------------------------------------------------------------------ 2. Sedes en Docker
    Write-Paso "Paso 2/3: quitando los contenedores de las sedes (Docker)..."
    $docker = Get-Docker
    if (-not $docker -or -not (Test-DockerEngine $docker)) {
        Write-Nota "Docker no está disponible: no hay contenedores de sedes que quitar."
    } else {
        # Contenedores de sedes y de compilación creados por iniciar.ps1 (etiqueta convitec.rol).
        $ids = Invoke-DockerTexto $docker @("ps", "-a", "-q", "--filter", "label=convitec.rol")
        $nombres = Invoke-DockerTexto $docker @("ps", "-a", "--filter", "label=convitec.rol", "--format", "{{.Names}}")
        $lista = @($ids.Texto -split "\s+" | Where-Object { $_ })
        if ($lista.Count -eq 0) {
            Write-Bien "No había contenedores de sedes de ConviTEC."
        } else {
            $quitar = Invoke-DockerTexto $docker (@("rm", "-f") + $lista)
            if ($quitar.Codigo -ne 0) { throw "No se pudieron quitar los contenedores de las sedes: $($quitar.Texto)" }
            Write-Bien "Contenedores quitados: $(($nombres.Texto -split "`n" | Where-Object { $_ }) -join ', ')."
        }
        if (Test-Path -LiteralPath $script:ArchivoComposeSedes) { Remove-Item -LiteralPath $script:ArchivoComposeSedes -Force -ErrorAction SilentlyContinue }
    }

    # ------------------------------------------------------------------ 3. RabbitMQ
    Write-Paso "Paso 3/3: deteniendo RabbitMQ (docker compose down)..."
    if (-not $docker) {
        Write-Nota "Docker no está instalado: no hay RabbitMQ que detener."
    } elseif (-not (Test-DockerEngine $docker)) {
        Write-Nota "Docker no está corriendo: RabbitMQ ya estaba detenido."
    } else {
        $anterior = $ErrorActionPreference
        $ErrorActionPreference = "Continue"   # docker compose escribe su progreso en la salida de error.
        # "$null |": docker recibe una entrada vacía y no toca la consola (si no, deja datos que "contestan" el Read-Host final).
        $null | & $docker compose -f (Join-Path $PSScriptRoot "docker-compose.yml") down | Out-Host
        $codigoCompose = $LASTEXITCODE
        $ErrorActionPreference = $anterior
        if ($codigoCompose -ne 0) { throw "docker compose down falló (código $codigoCompose). Revisa el mensaje de arriba." }
        Write-Bien "RabbitMQ detenido (sus colas y mensajes se conservan en el volumen de Docker)."
        Write-Host "    Docker Desktop sigue abierto; ciérralo desde la bandeja del sistema si ya no lo necesitas."
    }

    Write-Host ""
    Write-Host "ConviTEC está detenido." -ForegroundColor Green
} catch {
    $codigoSalida = 1
    Write-Host ""
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
}

if (-not $SinPausa) {
    try { $Host.UI.RawUI.FlushInputBuffer() } catch { }   # Descarta teclas o datos pendientes: que espere de verdad.
    Read-Host "Presiona Enter para cerrar" | Out-Null
}
exit $codigoSalida

<#
.SYNOPSIS
  Corre las pruebas de ConviTEC (dotnet test ConviTEC.sln) y muestra cuántas pasaron. Acceso directo: "Probar ConviTEC".

.DESCRIPTION
  Pensado para doble clic. Elige solo dónde correr las pruebas:
    * Si Smart App Control de Windows está ACTIVADO (bloquea las DLL recién compiladas, error 0x800711C7), las corre dentro de
      un contenedor Linux de Docker (mcr.microsoft.com/dotnet/sdk:8.0) sobre una copia del repositorio SIN bin/ ni obj/ de
      Windows. No hace falta desactivar Smart App Control.
    * Si no, las corre normalmente con dotnet. Si aun así Windows bloqueara alguna DLL, repite la ejecución en Docker.
  Al final muestra "N superadas, M fallidas" y deja la ventana abierta hasta presionar Enter (salvo -SinPausa).
  Los paquetes NuGet de la versión Docker se guardan en el volumen "convitec-nuget" (la primera vez descarga; luego es rápido).

.PARAMETER Docker
  Fuerza correr en Docker aunque Smart App Control no esté activo.

.PARAMETER Filtro
  Filtro de dotnet test (p. ej. "FullyQualifiedName~ServicioEntregasTests").

.PARAMETER SinPausa
  No espera Enter al final (para usarlo desde otra consola).
#>
[CmdletBinding()]
param(
    [switch]$Docker,
    [string]$Filtro,
    [switch]$SinPausa
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Set-Location -LiteralPath $PSScriptRoot
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8; $Host.UI.RawUI.WindowTitle = "Probar ConviTEC" } catch { }
. (Join-Path $PSScriptRoot "lib-convitec.ps1")

function Write-Paso([string]$texto) { Write-Host ""; Write-Host "==> $texto" -ForegroundColor Cyan }
function Write-Bien([string]$texto) { Write-Host "    $texto" -ForegroundColor Green }
function Write-Nota([string]$texto) { Write-Host "    $texto" -ForegroundColor Yellow }

# Corre dotnet test en el equipo; devuelve { Codigo, Texto }.
function Invoke-PruebasNormales([string]$filtro) {
    $argumentos = @("test", "ConviTEC.sln", "--nologo")
    if ($filtro) { $argumentos += @("--filter", $filtro) }
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $lineas = @()
    & dotnet @argumentos 2>&1 | ForEach-Object { $lineas += "$_"; Write-Host "    $_" }
    $codigo = $LASTEXITCODE
    $ErrorActionPreference = $anterior
    return [pscustomobject]@{ Codigo = $codigo; Texto = ($lineas -join "`n") }
}

# Corre dotnet test en un contenedor Linux; devuelve { Codigo, Texto }.
function Invoke-PruebasDocker([string]$docker, [string]$filtro) {
    $filtroDotnet = if ($filtro) { "--filter '$filtro'" } else { "" }
    # Script que se ejecuta DENTRO del contenedor: copia el repositorio (de solo lectura) sin bin/obj de Windows y prueba.
    $guion = @"
set -e
mkdir -p /work
tar -C /src --exclude=./.git --exclude=bin --exclude=obj --exclude=./logs --exclude=./defensa-local --exclude='./data/???' -cf - . | tar -C /work -xf -
cd /work
echo "SDK de .NET `$(dotnet --version) en Linux · `$(find . -name '*.cs' -not -path '*/obj/*' | wc -l) archivos .cs copiados (sin bin/obj de Windows)"
dotnet test ConviTEC.sln --nologo $filtroDotnet
"@
    # El script va en un archivo temporal (fin de línea Linux) montado en el contenedor: pasarlo como argumento rompe las comillas en Windows.
    $archivoGuion = Join-Path ([IO.Path]::GetTempPath()) "convitec-probar-$([guid]::NewGuid().ToString('N')).sh"
    [IO.File]::WriteAllText($archivoGuion, ($guion -replace "`r", ""), (New-Object Text.UTF8Encoding($false)))
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $lineas = @()
    try {
        & $docker run --rm `
            -v "${PSScriptRoot}:/src:ro" `
            -v "${archivoGuion}:/probar.sh:ro" `
            -v "convitec-nuget:/root/.nuget/packages" `
            -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 -e DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 `
            $script:ImagenSdk bash /probar.sh 2>&1 | ForEach-Object { $lineas += "$_"; Write-Host "    $_" }
        $codigo = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $anterior
        Remove-Item -LiteralPath $archivoGuion -Force -ErrorAction SilentlyContinue
    }
    return [pscustomobject]@{ Codigo = $codigo; Texto = ($lineas -join "`n") }
}

$codigoSalida = 0
try {
    Write-Host "ConviTEC - pruebas ($PSScriptRoot)" -ForegroundColor White
    $usarDocker = [bool]$Docker
    if ($usarDocker) {
        Write-Nota "Se pidió correr las pruebas en Docker."
    } elseif (Test-SmartAppControlActivo) {
        $usarDocker = $true
        Write-Nota "Smart App Control de Windows está activado: bloquea las DLL recién compiladas (error 0x800711C7)."
        Write-Nota "Las pruebas se ejecutan en un contenedor Linux de Docker; no hace falta desactivar Smart App Control."
    }

    $resultado = $null
    if (-not $usarDocker) {
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "No se encontró el SDK de .NET 8 (comando 'dotnet'). Instálalo desde https://dotnet.microsoft.com/download/dotnet/8.0." }
        Write-Paso "corriendo dotnet test en esta PC..."
        $resultado = Invoke-PruebasNormales $Filtro
        if ($resultado.Texto -match "800711C7|Control de aplicaciones") {
            Write-Nota "Windows bloqueó DLL de la compilación (0x800711C7): se repiten las pruebas dentro de Docker."
            $usarDocker = $true
        }
    }

    if ($usarDocker) {
        $dockerExe = Get-Docker
        if (-not $dockerExe) { throw "No se encontró Docker. Instala Docker Desktop (https://www.docker.com/products/docker-desktop/) y vuelve a intentarlo." }
        if (-not (Test-DockerEngine $dockerExe)) {
            $desktop = Join-Path $env:ProgramFiles "Docker\Docker\Docker Desktop.exe"
            if ((Test-Path -LiteralPath $desktop) -and -not (Get-Process -Name "Docker Desktop" -ErrorAction SilentlyContinue)) {
                Write-Nota "Docker no está corriendo: abriendo Docker Desktop..."
                Start-Process -FilePath $desktop | Out-Null
            }
            Write-Host "    Esperando al engine de Docker (máximo 120 s)" -NoNewline
            $reloj = [Diagnostics.Stopwatch]::StartNew()
            while (-not (Test-DockerEngine $dockerExe)) {
                if ($reloj.Elapsed.TotalSeconds -ge 120) { Write-Host ""; throw "Docker no respondió en 120 segundos. Abre Docker Desktop, espera a 'Engine running' y vuelve a intentarlo." }
                Write-Host "." -NoNewline
                Start-Sleep -Seconds 3
            }
            Write-Host ""
        }
        Write-Paso "corriendo dotnet test dentro de Docker ($($script:ImagenSdk))..."
        Write-Host "    La primera vez descarga la imagen y los paquetes NuGet (varios minutos); después es rápido." -ForegroundColor Gray
        $resultado = Invoke-PruebasDocker $dockerExe $Filtro
    }

    Write-Host ""
    Write-Host "================ RESULTADO ================" -ForegroundColor White
    $resumen = Get-ResumenPruebas $resultado.Texto
    if ($null -eq $resumen) {
        $codigoSalida = 1
        Write-Host "No se pudo leer el resumen de las pruebas (¿falló la compilación?). Revisa los mensajes de arriba." -ForegroundColor Red
    } else {
        $donde = if ($usarDocker) { "en Docker (Linux)" } else { "en esta PC" }
        $linea = "Pruebas $donde : $($resumen.Superadas) superadas, $($resumen.Fallidas) fallidas, $($resumen.Omitidas) omitidas, $($resumen.Total) en total."
        if ($resumen.Fallidas -eq 0 -and $resultado.Codigo -eq 0) { Write-Host $linea -ForegroundColor Green }
        else { $codigoSalida = 1; Write-Host $linea -ForegroundColor Red }
    }
} catch {
    $codigoSalida = 1
    Write-Host ""
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
}

if (-not $SinPausa) {
    try { $Host.UI.RawUI.FlushInputBuffer() } catch { }
    Read-Host "Presiona Enter para cerrar" | Out-Null
}
exit $codigoSalida

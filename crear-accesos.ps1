<#
.SYNOPSIS
  Crea en el escritorio los accesos directos "Iniciar ConviTEC" y "Detener ConviTEC".

.DESCRIPTION
  Cada acceso ejecuta:  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "<proyecto>\iniciar.ps1" (o detener.ps1)
  con "Iniciar en" = la carpeta del proyecto. Las rutas se calculan a partir de la ubicación de ESTE script, así que
  funciona en cualquier carpeta o computadora; si el proyecto se mueve, basta con ejecutarlo otra vez (sobrescribe
  los accesos). El escritorio se obtiene de Windows (también si está redirigido a OneDrive o en otro idioma).
  -ExecutionPolicy Bypass solo afecta a ese proceso: no cambia la política del sistema y evita el bloqueo de scripts
  descargados (p. ej. si el proyecto se bajó como .zip). -NoProfile evita que el perfil del usuario interfiera.

.PARAMETER Destino
  Carpeta donde crear los accesos (por defecto, el escritorio del usuario).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\crear-accesos.ps1
#>
[CmdletBinding()]
param(
    [string]$Destino = [Environment]::GetFolderPath("Desktop")
)

$ErrorActionPreference = "Stop"
$raiz = $PSScriptRoot
$powershell = Join-Path $env:SystemRoot "System32\WindowsPowerShell\v1.0\powershell.exe"

try {
    if ([string]::IsNullOrWhiteSpace($Destino) -or -not (Test-Path -LiteralPath $Destino -PathType Container)) {
        throw "No se encontró la carpeta de destino '$Destino'."
    }
    if (-not (Test-Path -LiteralPath $powershell)) { throw "No se encontró Windows PowerShell en '$powershell'." }

    $accesos = @(
        @{ Nombre = "Iniciar ConviTEC"; Script = "iniciar.ps1"; Descripcion = "Arranca Docker, RabbitMQ y todas las sedes de ConviTEC y abre el navegador"; Icono = "%SystemRoot%\System32\shell32.dll,137" },   # triángulo "play"
        @{ Nombre = "Detener ConviTEC"; Script = "detener.ps1"; Descripcion = "Cierra todas las sedes de ConviTEC y detiene RabbitMQ"; Icono = "%SystemRoot%\System32\shell32.dll,27" }      # botón de apagado
    )

    $shell = New-Object -ComObject WScript.Shell
    Write-Host "Creando accesos directos en $Destino" -ForegroundColor Cyan
    foreach ($acceso in $accesos) {
        $script = Join-Path $raiz $acceso.Script
        if (-not (Test-Path -LiteralPath $script)) { throw "No se encontró $script." }
        $archivo = Join-Path $Destino "$($acceso.Nombre).lnk"
        $atajo = $shell.CreateShortcut($archivo)
        $atajo.TargetPath = $powershell
        $atajo.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$script`""
        $atajo.WorkingDirectory = $raiz
        $atajo.Description = $acceso.Descripcion
        $atajo.IconLocation = $acceso.Icono
        $atajo.WindowStyle = 1   # Ventana normal: se ven los mensajes de cada paso.
        $atajo.Save()
        Write-Host "    $($acceso.Nombre)  ->  $script" -ForegroundColor Green
    }
    Write-Host "Listo. Haz doble clic en 'Iniciar ConviTEC' para arrancar todo y en 'Detener ConviTEC' para apagarlo."
} catch {
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

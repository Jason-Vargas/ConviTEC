<#
  Funciones compartidas por iniciar.ps1, detener.ps1 y probar.ps1 (se cargan con:  . (Join-Path $PSScriptRoot "lib-convitec.ps1") ).

  Objetivo: que todo funcione con los botones del escritorio aunque Smart App Control de Windows bloquee las DLL recién
  compiladas (error 0x800711C7, "Una directiva de Control de aplicaciones bloqueó este archivo"). Cuando está activo, las
  sedes y las pruebas se ejecutan dentro de contenedores Linux de Docker (SDK de .NET 8), que Smart App Control no controla.
  No hace falta (ni se intenta) cambiar la configuración de seguridad de Windows.
#>

$script:ImagenSdk = "mcr.microsoft.com/dotnet/sdk:8.0"
$script:RaizProyecto = $PSScriptRoot
$script:ProyectoCompose = "convitec"
$script:ArchivoComposeSedes = Join-Path $PSScriptRoot "docker-compose.sedes.generado.yml"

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

# Ejecuta docker y devuelve su salida (texto) y su código de salida; nunca lanza por la salida de error del programa.
function Invoke-DockerTexto([string]$docker, [string[]]$argumentos) {
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $salida = (& $docker @argumentos 2>&1 | ForEach-Object { "$_" }) -join "`n"
        return [pscustomobject]@{ Texto = $salida.Trim(); Codigo = $LASTEXITCODE }
    } finally { $ErrorActionPreference = $anterior }
}

# ¿Smart App Control está ACTIVADO? Registro: HKLM\SYSTEM\CurrentControlSet\Control\CI\Policy, VerifiedAndReputablePolicyState
# (0 = desactivado, 1 = activado, 2 = evaluación). Solo el valor 1 bloquea de verdad.
function Test-SmartAppControlActivo {
    try {
        $valor = (Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy" -Name VerifiedAndReputablePolicyState -ErrorAction Stop).VerifiedAndReputablePolicyState
        return ($valor -eq 1)
    } catch { return $false }
}

# ¿Windows bloquea esta DLL (0x800711C7)? Se intenta cargar en un proceso aparte (así no queda bloqueada en este).
function Test-DllBloqueada([string]$dll) {
    if (-not (Test-Path -LiteralPath $dll)) { return $false }
    $comando = "try { [void][Reflection.Assembly]::LoadFrom('$($dll -replace "'", "''")'); 'CARGO' } catch { `$_.Exception.Message }"
    $salida = (& (Join-Path $env:SystemRoot "System32\WindowsPowerShell\v1.0\powershell.exe") -NoProfile -Command $comando 2>&1 | Out-String)
    return ($salida -match "800711C7|Control de aplicaciones|Application Control")
}

# ¿Bloquea Windows alguna DLL principal de la compilación actual de las sedes?
function Test-CompilacionBloqueada {
    $carpeta = Join-Path $script:RaizProyecto "src\ConviTEC.Web\bin\Debug\net8.0"
    foreach ($nombre in "ConviTEC.Web.dll", "ConviTEC.Core.dll", "ConviTEC.Persistence.dll", "ConviTEC.DataStructures.dll") {
        if (Test-DllBloqueada (Join-Path $carpeta $nombre)) { return $true }
    }
    return $false
}

# Resume la salida de dotnet test (en español o inglés) en { Superadas, Fallidas, Omitidas, Total } o $null si no hay resumen.
function Get-ResumenPruebas([string]$texto) {
    $m = [regex]::Match($texto, "(?:Correctas|Con error|Passed|Failed)!\s*-\s*(?:Con error|Failed):\s*(\d+),\s*(?:Superado|Passed):\s*(\d+),\s*(?:Omitido|Skipped):\s*(\d+),\s*Total:\s*(\d+)")
    if (-not $m.Success) { return $null }
    return [pscustomobject]@{ Fallidas = [int]$m.Groups[1].Value; Superadas = [int]$m.Groups[2].Value; Omitidas = [int]$m.Groups[3].Value; Total = [int]$m.Groups[4].Value }
}

# Huella del código fuente: si no cambia, el contenedor de compilación no vuelve a compilar.
function Get-HuellaCodigo {
    $archivos = @(Get-ChildItem -Path (Join-Path $script:RaizProyecto "src") -Recurse -File |
        Where-Object { $_.FullName -notmatch "\\(bin|obj)\\" })
    foreach ($nombre in "Directory.Build.props", "BannedSymbols.txt", "global.json") {
        $ruta = Join-Path $script:RaizProyecto $nombre
        if (Test-Path -LiteralPath $ruta) { $archivos += Get-Item -LiteralPath $ruta }
    }
    $nombres = @($archivos | ForEach-Object { $_.FullName } | Sort-Object)
    $acumulado = New-Object System.Text.StringBuilder
    foreach ($nombre in $nombres) {
        [void]$acumulado.Append((Get-FileHash -LiteralPath $nombre -Algorithm SHA256).Hash)
    }
    $bytes = [Text.Encoding]::UTF8.GetBytes($acumulado.ToString())
    $sha = [Security.Cryptography.SHA256]::Create()
    return ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace "-", "").Substring(0, 24)
}

function Get-NombreContenedorSede([string]$codigo) { return "convitec-sede-$($codigo.ToLowerInvariant())" }

# Estado ("running", "exited", ...) del contenedor de una sede; $null si no existe.
function Get-EstadoContenedorSede([string]$docker, [string]$codigo) {
    $r = Invoke-DockerTexto $docker @("inspect", "-f", "{{.State.Status}}", (Get-NombreContenedorSede $codigo))
    if ($r.Codigo -ne 0) { return $null }
    return $r.Texto
}

# Explica en español por qué se cerró una sede dentro de Docker, con lo último que dijo su contenedor.
function Get-ErrorContenedorSede([string]$docker, [string]$codigo) {
    $r = Invoke-DockerTexto $docker @("logs", "--tail", "25", (Get-NombreContenedorSede $codigo))
    $texto = $r.Texto
    $pista = ""
    if ($texto -match "Address already in use|address already in use|Failed to bind") { $pista = "Pista: el puerto de la sede ya está ocupado por otro programa; ciérralo o ejecuta 'Detener ConviTEC'." }
    elseif ($texto -match "ConfiguracionRedInvalida|grafo\.json") { $pista = "Pista: falta o está dañado data\grafo.json." }
    elseif ($texto -match "no está declarada") { $pista = "Pista: esa sede no está en data\grafo.json." }
    elseif ($texto -match "800711C7|Application Control") { $pista = "Pista: Windows bloqueó el archivo, pero esto corre en Linux; reintenta con 'Detener ConviTEC' e 'Iniciar ConviTEC'." }
    $lineas = @($texto -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last 12 | ForEach-Object { "      | $_" })
    $mensaje = "La sede $codigo se cerró al arrancar dentro de Docker (contenedor $(Get-NombreContenedorSede $codigo)). Esto dijo el contenedor:`n$($lineas -join "`n")"
    if ($pista) { $mensaje += "`n    $pista" }
    return $mensaje
}

# Zona horaria de esta PC en formato Linux (para los contenedores). Las salidas diarias (11:00 y 15:00) son hora LOCAL: dentro de un
# contenedor, sin esto, la hora sería UTC. Se traducen las zonas más comunes; para el resto se usa el desfase actual (Etc/GMT±N).
function Get-ZonaHorariaLinux {
    try {
        $zona = Get-TimeZone
        $mapa = @{
            "Central America Standard Time" = "America/Costa_Rica"
            "Central Standard Time" = "America/Chicago"
            "Central Standard Time (Mexico)" = "America/Mexico_City"
            "Eastern Standard Time" = "America/New_York"
            "Mountain Standard Time" = "America/Denver"
            "Pacific Standard Time" = "America/Los_Angeles"
            "SA Pacific Standard Time" = "America/Bogota"
            "Romance Standard Time" = "Europe/Paris"
            "W. Europe Standard Time" = "Europe/Berlin"
            "UTC" = "UTC"
        }
        if ($mapa.ContainsKey($zona.Id)) { return $mapa[$zona.Id] }
        $horas = [int][Math]::Round($zona.GetUtcOffset([DateTime]::Now).TotalHours)
        if ($horas -eq 0) { return "UTC" }
        $signo = if ($horas -gt 0) { "-" } else { "+" }   # Etc/GMT+6 significa UTC-6 (el signo está invertido).
        return "Etc/GMT$signo$([Math]::Abs($horas))"
    } catch { return "UTC" }
}

# Escribe docker-compose.sedes.generado.yml con un servicio por sede (puerto = 5101 + posición en grafo.json), más un servicio de
# compilación que se ejecuta UNA vez y deja la aplicación publicada en un volumen compartido por todas las sedes. Las sedes salen
# de data/grafo.json: no hay ninguna escrita a mano.
function Write-ComposeSedes([object[]]$sedes, [string]$broker, [string]$huella) {
    $raiz = ($script:RaizProyecto -replace "\\", "/")
    $zonaHoraria = Get-ZonaHorariaLinux
    $l = @()   # Líneas del archivo (arreglo de texto).
    $l += ("# GENERADO por iniciar.ps1 a partir de data/grafo.json. No se edita a mano ni se sube a git.")
    $l += ("name: $($script:ProyectoCompose)")
    $l += ("services:")
    $l += ("  compilar:")
    $l += ("    image: $($script:ImagenSdk)")
    $l += ("    container_name: convitec-compilar")
    $l += ("    labels: { convitec.rol: compilar }")
    $l += ("    restart: `"no`"")
    $l += ("    environment: [ DOTNET_CLI_TELEMETRY_OPTOUT=1, DOTNET_NOLOGO=1, DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 ]")
    $l += ("    volumes:")
    $l += ("      - `"${raiz}:/src:ro`"")
    $l += ("      - convitec-app:/app")
    $l += ("      - convitec-nuget:/root/.nuget/packages")
    $l += ("    command:")
    $l += ("      - bash")
    $l += ("      - -c")
    $l += ("      - |")
    $l += ("        set -e")
    $l += ("        if [ -f /app/ConviTEC.Web.dll ] && [ `"`$`$(cat /app/.huella 2>/dev/null)`" = `"$huella`" ]; then")
    $l += ("          echo `"Compilación vigente (el código no cambió desde la última vez).`"; exit 0")
    $l += ("        fi")
    $l += ("        echo `"Compilando ConviTEC.Web en Linux (la primera vez descarga los paquetes NuGet)...`"")
    $l += ("        rm -rf /work && mkdir -p /work")
    $l += ("        tar -C /src --exclude=./.git --exclude=bin --exclude=obj --exclude=./logs --exclude=./defensa-local --exclude=./tests --exclude='./data/???' -cf - . | tar -C /work -xf -")
    $l += ("        cd /work")
    $l += ("        find /app -mindepth 1 -delete")
    $l += ("        dotnet publish src/ConviTEC.Web/ConviTEC.Web.csproj -c Release -o /app --nologo -v minimal")
    $l += ("        echo `"$huella`" > /app/.huella")
    foreach ($s in $sedes) {
        $nombre = Get-NombreContenedorSede $s.Codigo
        $l += ("  sede-$($s.Codigo.ToLowerInvariant()):")
        $l += ("    image: $($script:ImagenSdk)")
        $l += ("    container_name: $nombre")
        $l += ("    labels: { convitec.rol: sede, convitec.sede: $($s.Codigo) }")
        $l += ("    restart: `"no`"")
        $l += ("    working_dir: /app")
        $l += ("    environment: [ TZ=$zonaHoraria ]")
        $l += ("    depends_on:")
        $l += ("      compilar: { condition: service_completed_successfully }")
        $l += ("    ports:")
        $l += ("      - `"$($s.Puerto):$($s.Puerto)`"")
        $l += ("    volumes:")
        $l += ("      - convitec-app:/app:ro")
        $l += ("      - `"${raiz}/data:/data`"")
        $l += ("    command: [ dotnet, ConviTEC.Web.dll, --sede, $($s.Codigo), --puerto, `"$($s.Puerto)`", --rabbit, `"$broker`", --datos, /data ]")
    }
    $l += ("volumes:")
    $l += ("  convitec-app:")
    $l += ("  convitec-nuget:")
    [IO.File]::WriteAllText($script:ArchivoComposeSedes, (($l -join "`n") + "`n"), (New-Object Text.UTF8Encoding($false)))
}

# Levanta las sedes indicadas como contenedores. Devuelve un objeto por sede (como run-sedes.ps1 -PassThru).
#   $seleccion: objetos de grafo.json (codigo, nombre) · $todas: todas las de grafo.json (para calcular el puerto)
#   $broker: nombre del servicio de RabbitMQ en Docker ("rabbitmq") o IP/nombre de la PC del broker
#   $conBrokerLocal: incluir docker-compose.yml (RabbitMQ en esta misma red de Docker)
function Start-SedesDocker([string]$docker, [object[]]$seleccion, [object[]]$todas, [string]$broker, [bool]$conBrokerLocal, [int]$puertoInicial = 5101) {
    $codigosTodas = @($todas | ForEach-Object { $_.codigo })
    $resultado = @()
    $porIniciar = @()
    foreach ($sede in $seleccion) {
        $codigo = $sede.codigo
        $puerto = $puertoInicial + [array]::IndexOf($codigosTodas, $codigo)
        $objeto = [pscustomobject]@{ Sede = $codigo; Nombre = $sede.nombre; Puerto = $puerto; Url = "http://localhost:$puerto"; Estado = "Docker" }
        $estado = Get-EstadoContenedorSede $docker $codigo
        if ($estado -eq "running") {
            # Nunca se levanta dos veces la misma sede.
            Write-Host "    La sede $codigo ya está corriendo en Docker: no se inicia otra vez." -ForegroundColor Yellow
            $objeto.Estado = "YaCorriendo"
        } else {
            if ($estado) { [void](Invoke-DockerTexto $docker @("rm", "-f", (Get-NombreContenedorSede $codigo))) }
            $porIniciar += [pscustomobject]@{ Codigo = $codigo; Puerto = $puerto }
        }
        $resultado += $objeto
    }
    if ($porIniciar.Count -eq 0) { return $resultado }

    Write-ComposeSedes $porIniciar $broker (Get-HuellaCodigo)
    $archivos = @("-p", $script:ProyectoCompose)
    if ($conBrokerLocal) { $archivos += @("-f", (Join-Path $script:RaizProyecto "docker-compose.yml")) }
    $archivos += @("-f", $script:ArchivoComposeSedes)

    Write-Host "    Compilando (una sola vez, en un contenedor Linux) y levantando: $(($porIniciar | ForEach-Object { $_.Codigo }) -join ', ')." -ForegroundColor Gray
    Write-Host "    La primera vez descarga paquetes y puede tardar unos minutos; las siguientes veces es casi inmediato." -ForegroundColor Gray
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $null | & $docker compose @archivos up -d 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ -match "\S" } | ForEach-Object { Write-Host "      $_" -ForegroundColor DarkGray }
    $codigoCompose = $LASTEXITCODE
    $ErrorActionPreference = $anterior
    if ($codigoCompose -ne 0) {
        $registro = Invoke-DockerTexto $docker @("logs", "--tail", "20", "convitec-compilar")
        $detalle = if ($registro.Codigo -eq 0 -and $registro.Texto) { "`n    Salida de la compilación en Docker:`n" + (($registro.Texto -split "`n" | ForEach-Object { "      | $_" }) -join "`n") } else { "" }
        throw "No se pudieron levantar las sedes en Docker (docker compose terminó con código $codigoCompose). Si dice que un puerto ya está en uso, ejecuta 'Detener ConviTEC' y vuelve a iniciar.$detalle"
    }
    return $resultado
}

# Cierra los procesos de sedes de ConviTEC lanzados desde src\ConviTEC.Web\bin\ (y las ventanas de PowerShell que los abrieron).
function Stop-SedesDeWindows {
    $carpetaBin = (Join-Path $script:RaizProyecto "src\ConviTEC.Web\bin\").ToLowerInvariant()
    $propios = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and $_.CommandLine -and
        (($_.CommandLine -replace "/", "\").ToLowerInvariant().Contains($carpetaBin)) -and $_.CommandLine -match "--sede"
    })
    foreach ($proceso in $propios) { try { Stop-Process -Id $proceso.ProcessId -Force -ErrorAction Stop } catch { } }
}

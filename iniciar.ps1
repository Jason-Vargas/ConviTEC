<#
.SYNOPSIS
  Arranca ConviTEC en esta computadora, sola (modo Local) o junto con otras PCs (modos Broker y Sede), y comprueba
  qué sedes están realmente conectadas al broker RabbitMQ.

.DESCRIPTION
  Pensado para doble clic (acceso directo "Iniciar ConviTEC", ver crear-accesos.ps1). Al abrirlo pregunta el modo:

    1) Local   Todo en ESTA PC: Docker + RabbitMQ + todas las sedes de data/grafo.json.
    2) Broker  Esta PC corre RabbitMQ (y, si se desea, algunas sedes). Otras PCs se conectan a ella.
               Muestra la IP que deben usar y deja abierto el firewall (si se ejecuta como administrador).
    3) Sede    Esta PC solo corre sedes y se conecta al RabbitMQ de OTRA PC (pide su IP y comprueba que responda).

  Pasos: Docker y RabbitMQ (solo Local y Broker) -> sedes de esta PC -> espera a que respondan por HTTP ->
  VERIFICACIÓN DE LA RED: consulta al panel de RabbitMQ (puerto 15672) qué sedes tienen consumidor conectado,
  desde qué dirección se conectan y espera (hasta -EsperaConexionSegundos) a que se unan las de las otras PCs.
  Si algo falla, muestra el error y deja la ventana abierta hasta presionar Enter.
  Si se ejecuta dos veces, las sedes que ya corren no se duplican (run-sedes.ps1 detecta el puerto ocupado).

.PARAMETER Modo
  Local, Broker o Sede. Si se omite, se pregunta (con -SinPausa y sin -Modo se usa Local).

.PARAMETER RabbitHost
  IP o nombre de la PC del broker (solo modo Sede; si se omite, se pregunta).

.PARAMETER Sedes
  Códigos de las sedes que correrán en esta PC (por defecto: Local = todas; Broker = se pregunta; Sede = se pregunta).

.PARAMETER SinPausa
  No espera al final ni hace preguntas (para ejecutarlo desde otra consola o en pruebas automáticas).

.PARAMETER SinNavegador
  No abre el navegador al terminar.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\iniciar.ps1

.EXAMPLE
  .\iniciar.ps1 -Modo Sede -RabbitHost 192.168.1.50 -Sedes SJO,LIM
#>
[CmdletBinding()]
param(
    [ValidateSet("Local", "Broker", "Sede")]
    [string]$Modo,
    [string]$RabbitHost,
    [string[]]$Sedes,
    [string]$UsuarioRabbit = "convitec",
    [string]$ClaveRabbit = "convitec",
    [int]$EsperaConexionSegundos = 60,
    [switch]$Docker,
    [switch]$SinDocker,
    [switch]$SinPausa,
    [switch]$SinNavegador
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"   # Sin barras de progreso de Invoke-RestMethod (y más rápido en PS 5.1).
Set-Location -LiteralPath $PSScriptRoot    # Un acceso directo puede arrancar en cualquier carpeta.
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8; $Host.UI.RawUI.WindowTitle = "Iniciar ConviTEC" } catch { }

. (Join-Path $PSScriptRoot "lib-convitec.ps1")   # Docker, Smart App Control y sedes en contenedores (compartido con detener.ps1 y probar.ps1).

$PuertoAmqp = 5672            # docker-compose.yml: "5672:5672"
$PuertoPanel = 15672          # docker-compose.yml: "15672:15672"
$LimiteDockerSegundos = 120
$LimiteRabbitSegundos = 120
$LimiteSedesSegundos = 90
$script:NumeroPaso = 0

function Write-Paso([string]$texto) { $script:NumeroPaso++; Write-Host ""; Write-Host "==> Paso $($script:NumeroPaso): $texto" -ForegroundColor Cyan }
function Write-Bien([string]$texto) { Write-Host "    $texto" -ForegroundColor Green }
function Write-Nota([string]$texto) { Write-Host "    $texto" -ForegroundColor Yellow }

# Pregunta con valor por defecto (Enter lo acepta).
function Read-Texto([string]$pregunta, [string]$porDefecto = "") {
    $sufijo = if ($porDefecto) { " [$porDefecto]" } else { "" }
    $respuesta = Read-Host "$pregunta$sufijo"
    if ([string]::IsNullOrWhiteSpace($respuesta)) { return $porDefecto }
    return $respuesta.Trim()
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

# Direcciones IPv4 de esta PC en la red local (sin loopback ni autoasignadas), para indicarlas a las otras PCs.
function Get-IpsLocales {
    $ips = @()
    try {
        foreach ($direccion in @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction Stop)) {
            $ip = $direccion.IPAddress
            if ($ip -notlike "127.*" -and $ip -notlike "169.254.*") { $ips += $ip }
        }
    } catch { }
    return $ips
}

# Consumidores del broker (API de administración): quién escucha en cada cola y desde qué dirección.
# Devuelve $null si el panel no responde (p. ej. puerto 15672 bloqueado por el firewall); un arreglo (posiblemente
# vacío) si responde.
function Get-ConsumidoresBroker([string]$equipo) {
    try {
        $credencial = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("${UsuarioRabbit}:${ClaveRabbit}"))
        $respuesta = Invoke-RestMethod -Uri "http://${equipo}:$PuertoPanel/api/consumers" -TimeoutSec 4 -UseBasicParsing `
            -Headers @{ Authorization = "Basic $credencial" }
        return , @($respuesta)
    } catch {
        return $null
    }
}

# Para cada sede de grafo.json: ¿tiene un consumidor en su cola "sede.{CODIGO}" y desde qué dirección?
function Get-EstadoSedesEnBroker([object[]]$declaradas, [object[]]$consumidores) {
    $estado = @()
    foreach ($declarada in $declaradas) {
        $codigo = $declarada.codigo
        $origen = $null
        $cantidad = 0   # Consumidores de sede.{CODIGO}: debe haber UNO (la instancia de esa sede).
        foreach ($consumidor in $consumidores) {
            if ($consumidor.queue -and $consumidor.queue.name -eq "sede.$codigo") {
                $cantidad++
                if ($null -eq $origen) {
                    $origen = if ($consumidor.channel_details -and $consumidor.channel_details.peer_host) { "$($consumidor.channel_details.peer_host)" } else { "?" }
                }
            }
        }
        $estado += [pscustomobject]@{ Sede = $codigo; Nombre = $declarada.nombre; Conectada = ($cantidad -gt 0); Origen = $origen; Consumidores = $cantidad }
    }
    return $estado
}

# Verifica que Docker esté instalado y su engine corriendo (abre Docker Desktop si hace falta). Devuelve la ruta de docker.
function Assert-DockerListo {
    Write-Paso "verificando que Docker esté corriendo..."
    $dockerExe = Get-Docker
    if (-not $dockerExe) {
        throw "No se encontró Docker. Instala Docker Desktop (https://www.docker.com/products/docker-desktop/) y vuelve a intentarlo."
    }
    if (Test-DockerEngine $dockerExe) {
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
        while (-not (Test-DockerEngine $dockerExe)) {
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
    return $dockerExe
}

$codigoSalida = 0
try {
    Write-Host "ConviTEC - arranque ($PSScriptRoot)" -ForegroundColor White

    # ------------------------------------------------------------------ requisitos
    $archivoGrafo = Join-Path $PSScriptRoot "data\grafo.json"
    if (-not (Test-Path -LiteralPath $archivoGrafo)) { throw "No se encontró $archivoGrafo." }
    $declaradas = @((Get-Content -Raw -Encoding UTF8 -LiteralPath $archivoGrafo | ConvertFrom-Json).sedes)
    if ($declaradas.Count -eq 0) { throw "data/grafo.json no declara ninguna sede." }
    $codigosDeclarados = @($declaradas | ForEach-Object { $_.codigo })

    # ------------------------------------------------------------------ modo de ejecución
    if (-not $Modo) {
        if ($SinPausa) {
            $Modo = "Local"
        } else {
            Write-Host ""
            Write-Host "¿Cómo se va a ejecutar ConviTEC?" -ForegroundColor White
            Write-Host "  1) Local   - todo en ESTA computadora (RabbitMQ + todas las sedes)"
            Write-Host "  2) Broker  - esta PC corre RabbitMQ (y quizá algunas sedes); otra(s) PC(s) se conectan a ella"
            Write-Host "  3) Sede    - esta PC solo corre sedes y se conecta al RabbitMQ de OTRA PC"
            do {
                $opcion = Read-Texto "Elige 1, 2 o 3" "1"
                $Modo = switch ($opcion) { "1" { "Local" } "2" { "Broker" } "3" { "Sede" } default { $null } }
                if (-not $Modo) { Write-Nota "Opción no válida." }
            } while (-not $Modo)
        }
    }
    Write-Host "Modo: $Modo" -ForegroundColor White

    # Sedes que correrán en esta PC.
    $sedesAqui = @()
    if ($Sedes) {
        foreach ($codigo in $Sedes) {
            foreach ($parte in ($codigo -split ",")) {
                $limpio = $parte.Trim().ToUpperInvariant()
                if (-not $limpio) { continue }
                if ($codigosDeclarados -notcontains $limpio) {
                    throw "La sede '$limpio' no está en data/grafo.json. Disponibles: $($codigosDeclarados -join ', ')."
                }
                if ($sedesAqui -notcontains $limpio) { $sedesAqui += $limpio }
            }
        }
    } elseif ($Modo -eq "Local") {
        $sedesAqui = $codigosDeclarados
    } elseif (-not $SinPausa) {
        Write-Host ""
        Write-Host "Sedes de la red: $(($declaradas | ForEach-Object { "$($_.codigo)=$($_.nombre)" }) -join ', ')"
        $mensaje = if ($Modo -eq "Broker") { "Sedes que correrán en esta PC, separadas por coma (Enter = ninguna)" } else { "Sedes que correrán en esta PC, separadas por coma" }
        do {
            $entrada = Read-Texto $mensaje ""
            $sedesAqui = @()
            $invalidas = @()
            foreach ($parte in ($entrada -split "[,; ]+")) {
                $limpio = $parte.Trim().ToUpperInvariant()
                if (-not $limpio) { continue }
                if ($codigosDeclarados -contains $limpio) { if ($sedesAqui -notcontains $limpio) { $sedesAqui += $limpio } } else { $invalidas += $limpio }
            }
            if ($invalidas.Count -gt 0) { Write-Nota "Códigos desconocidos: $($invalidas -join ', ')."; $sedesAqui = @(); $entrada = "x" ; continue }
            if ($Modo -eq "Sede" -and $sedesAqui.Count -eq 0) { Write-Nota "En modo Sede debes indicar al menos una sede."; $entrada = "x" }
            else { $entrada = "" }
        } while ($entrada -eq "x")
    }
    if ($Modo -eq "Sede" -and $sedesAqui.Count -eq 0) { throw "En modo Sede indica las sedes de esta PC con -Sedes (p. ej. -Sedes SJO,LIM)." }

    # Dirección del broker que usarán las sedes de esta PC.
    $hostBroker = "localhost"
    if ($Modo -eq "Sede") {
        if (-not $RabbitHost -and -not $SinPausa) { $RabbitHost = Read-Texto "IP o nombre de la PC que corre RabbitMQ (la que eligió el modo Broker)" "" }
        if (-not $RabbitHost) { throw "En modo Sede indica la IP de la PC del broker con -RabbitHost (p. ej. -RabbitHost 192.168.1.50)." }
        $hostBroker = $RabbitHost.Trim()
    }

    # ------------------------------------------------------------------ ¿Las sedes van en Docker?
    # Con Smart App Control ACTIVADO, Windows bloquea las DLL recién compiladas (0x800711C7): las sedes se ejecutan entonces en
    # contenedores Linux, que no controla. No hace falta (ni se intenta) cambiar la seguridad de Windows.
    $usarDocker = $false
    $dockerExe = $null
    if ($sedesAqui.Count -gt 0) {
        if ($Docker) {
            $usarDocker = $true
            Write-Nota "Se pidió ejecutar las sedes en contenedores Docker."
        } elseif (-not $SinDocker -and (Test-SmartAppControlActivo)) {
            $usarDocker = $true
            Write-Host ""
            Write-Nota "Smart App Control de Windows está ACTIVADO: bloquea las DLL recién compiladas (error 0x800711C7)."
            Write-Nota "Por eso las sedes de esta PC se ejecutarán en contenedores Docker (Linux). No hace falta desactivar Smart App Control."
        }
    }

    if (-not $usarDocker -and $sedesAqui.Count -gt 0 -and -not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw "No se encontró el SDK de .NET 8 (comando 'dotnet'). Instálalo desde https://dotnet.microsoft.com/download/dotnet/8.0 y vuelve a intentarlo (o usa Docker: Smart App Control activo o la opción -Docker)."
    }

    # ------------------------------------------------------------------ Docker + RabbitMQ (Local y Broker; también las sedes en Docker)
    if ($Modo -ne "Sede" -or $usarDocker) {
        $dockerExe = Assert-DockerListo
    }
    if ($Modo -ne "Sede") {

        Write-Paso "levantando RabbitMQ (docker compose up -d)..."
        $anterior = $ErrorActionPreference
        $ErrorActionPreference = "Continue"   # docker compose escribe su progreso en la salida de error.
        # "$null |": docker recibe una entrada vacía y no toca la consola (si no, deja datos que "contestan" el Read-Host final).
        $null | & $dockerExe compose -f (Join-Path $PSScriptRoot "docker-compose.yml") up -d | Out-Host
        $codigoCompose = $LASTEXITCODE
        $ErrorActionPreference = $anterior
        if ($codigoCompose -ne 0) {
            throw "docker compose up -d falló (código $codigoCompose). Revisa el mensaje de arriba; si los puertos $PuertoAmqp o $PuertoPanel están ocupados, detén el otro RabbitMQ."
        }
        Write-Bien "Contenedor convitec-rabbitmq en marcha."

        Write-Paso "esperando a que RabbitMQ acepte conexiones en el puerto $PuertoAmqp..."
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
        Write-Bien "RabbitMQ listo. Panel: http://localhost:$PuertoPanel ($UsuarioRabbit / $ClaveRabbit)"

        if ($Modo -eq "Broker") {
            $ips = @(Get-IpsLocales)
            Write-Host ""
            Write-Host "    Esta PC es el BROKER. En las otras PCs ejecuta Iniciar ConviTEC, elige 'Sede' e ingresa una de estas IP:" -ForegroundColor White
            if ($ips.Count -eq 0) { Write-Nota "No se pudo detectar la IP; búscala con 'ipconfig' (Dirección IPv4)." }
            foreach ($ip in $ips) { Write-Host "      $ip" -ForegroundColor Green }

            # El firewall de Windows bloquea las conexiones entrantes: se abren AMQP (5672) y el panel (15672).
            $reglas = @(
                @{ Nombre = "ConviTEC RabbitMQ AMQP"; Puerto = $PuertoAmqp },
                @{ Nombre = "ConviTEC RabbitMQ Panel"; Puerto = $PuertoPanel }
            )
            $esAdmin = $false
            try { $esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) } catch { }
            foreach ($regla in $reglas) {
                $existe = $false
                try { $existe = [bool](Get-NetFirewallRule -DisplayName $regla.Nombre -ErrorAction SilentlyContinue) } catch { }
                if ($existe) { continue }
                if ($esAdmin) {
                    try {
                        New-NetFirewallRule -DisplayName $regla.Nombre -Direction Inbound -Protocol TCP -LocalPort $regla.Puerto -Action Allow | Out-Null
                        Write-Bien "Firewall: puerto $($regla.Puerto) abierto ($($regla.Nombre))."
                    } catch { Write-Nota "No se pudo abrir el puerto $($regla.Puerto) en el firewall: $($_.Exception.Message)" }
                } else {
                    Write-Nota "Firewall: falta abrir el puerto $($regla.Puerto). Ejecuta en PowerShell como administrador:"
                    Write-Host "      New-NetFirewallRule -DisplayName '$($regla.Nombre)' -Direction Inbound -Protocol TCP -LocalPort $($regla.Puerto) -Action Allow"
                }
            }
        }
    } else {
        # ------------------------------------------------------------ Modo Sede: comprobar que el broker remoto responde
        Write-Paso "comprobando que el RabbitMQ de ${hostBroker}:$PuertoAmqp responde..."
        $intentos = 0
        while (-not (Test-RabbitListo $hostBroker $PuertoAmqp)) {
            $intentos++
            Write-Nota "No hay respuesta de ${hostBroker}:$PuertoAmqp. Verifica que: (1) la otra PC ya ejecutó Iniciar ConviTEC en modo Broker, (2) ambas PCs están en la misma red, (3) el firewall de la otra PC permite el puerto $PuertoAmqp."
            if ($SinPausa -or $intentos -ge 3) {
                throw "No se pudo conectar con el broker en ${hostBroker}:$PuertoAmqp."
            }
            $nuevo = Read-Texto "Escribe otra IP, o Enter para reintentar con ${hostBroker}" $hostBroker
            $hostBroker = $nuevo
        }
        Write-Bien "RabbitMQ en $hostBroker responde."
    }

    # ------------------------------------------------------------------ Sedes de esta PC (procesos de Windows o contenedores Docker)
    $sedesLevantadas = @()
    if ($sedesAqui.Count -gt 0) {
        $seleccionSedes = @($declaradas | Where-Object { $sedesAqui -contains $_.codigo })
        # En Docker, el RabbitMQ de esta misma PC se alcanza por el nombre de su servicio; en modo Sede, por la IP del broker remoto.
        $brokerDeLasSedes = if ($Modo -eq "Sede") { $hostBroker } else { "rabbitmq" }
        $reintentarEnDocker = $true
        while ($reintentarEnDocker) {
            $reintentarEnDocker = $false
            $bloqueadoPorWindows = $false

            if ($usarDocker) {
                Write-Paso "levantando las sedes de esta PC en Docker: $($sedesAqui -join ', ')..."
                $sedesLevantadas = @(Start-SedesDocker $dockerExe $seleccionSedes $declaradas $brokerDeLasSedes ($Modo -ne "Sede"))
            } else {
                Write-Paso "compilando y levantando las sedes de esta PC: $($sedesAqui -join ', ') (run-sedes.ps1)..."
                $sedesLevantadas = @(& (Join-Path $PSScriptRoot "run-sedes.ps1") -Sedes $sedesAqui -RabbitHost $hostBroker -PassThru)
                if ($sedesLevantadas.Count -eq 0) { throw "run-sedes.ps1 no levantó ninguna sede." }
            }
            $yaCorrian = @($sedesLevantadas | Where-Object { $_.Estado -eq "YaCorriendo" })
            if ($yaCorrian.Count -gt 0) {
                Write-Nota "Ya estaban corriendo (no se iniciaron de nuevo): $(($yaCorrian | ForEach-Object { $_.Sede }) -join ', '). Si son procesos viejos o huérfanos, ejecuta 'Detener ConviTEC' y vuelve a iniciar."
            }

            Write-Paso "esperando a que cada sede responda por HTTP (máximo $LimiteSedesSegundos s)..."
            $pendientes = $sedesLevantadas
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
                    }
                }
                $pendientes = $siguenPendientes
                if ($pendientes.Count -eq 0) { break }
                # Tras unos segundos, una sede recién iniciada que ya no está viva se cayó.
                if ($reloj.Elapsed.TotalSeconds -ge 8) {
                    if ($usarDocker) {
                        $muertas = @($pendientes | Where-Object { $_.Estado -eq "Docker" -and ((Get-EstadoContenedorSede $dockerExe $_.Sede) -notin @("running", "created", "restarting")) })
                        if ($muertas.Count -gt 0) {
                            throw ((@($muertas | ForEach-Object { Get-ErrorContenedorSede $dockerExe $_.Sede }) -join "`n") + "`n    Corrige el problema, ejecuta 'Detener ConviTEC' y vuelve a iniciar.")
                        }
                    } else {
                        $caidas = @($pendientes | Where-Object { $_.Estado -eq "Iniciada" -and -not (Test-SedeViva $_.Sede) })
                        if ($caidas.Count -gt 0) {
                            if (Test-CompilacionBloqueada) { $bloqueadoPorWindows = $true; break }
                            $lista = ($caidas | ForEach-Object { $_.Sede }) -join ", "
                            throw "La(s) sede(s) $lista se cerraron al arrancar. Su ventana muestra el error (queda abierta); corrígelo, ejecuta 'Detener ConviTEC' y vuelve a iniciar."
                        }
                    }
                }
                if ($reloj.Elapsed.TotalSeconds -ge $LimiteSedesSegundos) {
                    $lista = ($pendientes | ForEach-Object { "$($_.Sede) ($($_.Url))" }) -join ", "
                    throw "Estas sedes no respondieron en $LimiteSedesSegundos segundos: $lista. Revisa su ventana o contenedor para ver el error (o si otro programa ocupa su puerto)."
                }
                Start-Sleep -Seconds 2
            }

            if ($bloqueadoPorWindows) {
                # Las sedes de Windows se cerraron con 0x800711C7: se pasan a Docker sin pedirle nada al usuario.
                Write-Host ""
                Write-Nota "Windows bloqueó las DLL de las sedes (error 0x800711C7, Smart App Control). Se cierran esos procesos y las sedes se levantan en Docker."
                Stop-SedesDeWindows
                $usarDocker = $true
                if ($null -eq $dockerExe) { $dockerExe = Assert-DockerListo }
                $reintentarEnDocker = $true
            }
        }
    } else {
        Write-Nota "Esta PC no correrá sedes (solo el broker)."
    }

    # ------------------------------------------------------------------ Verificación de la red de sedes
    Write-Paso "verificando qué sedes están conectadas al broker ($hostBroker)..."
    $esperaTotal = if ($Modo -eq "Local") { 20 } else { $EsperaConexionSegundos }
    $verificado = $false     # ¿se pudo consultar el panel?
    $estado = @()
    $terminar = $false
    while (-not $terminar) {
        $reloj = [Diagnostics.Stopwatch]::StartNew()
        while ($true) {
            $consumidores = Get-ConsumidoresBroker $hostBroker
            if ($null -ne $consumidores) {
                $verificado = $true
                $estado = @(Get-EstadoSedesEnBroker $declaradas $consumidores)
                if (@($estado | Where-Object { -not $_.Conectada }).Count -eq 0) { break }
            }
            if ($reloj.Elapsed.TotalSeconds -ge $esperaTotal) { break }
            Start-Sleep -Seconds 3
        }

        if (-not $verificado) { break }
        $faltan = @($estado | Where-Object { -not $_.Conectada })
        if ($faltan.Count -eq 0 -or $Modo -eq "Local" -or $SinPausa) { break }

        Write-Nota "Faltan por conectarse: $(($faltan | ForEach-Object { $_.Sede }) -join ', ')."
        $respuesta = Read-Texto "Enter = seguir esperando a la otra PC otros $esperaTotal s; escribe N para continuar sin esperar" ""
        if ($respuesta -match "^[nN]") { $terminar = $true }
    }

    if (-not $verificado) {
        Write-Nota "No se pudo consultar el panel de RabbitMQ en http://${hostBroker}:$PuertoPanel (¿firewall o credenciales?)."
        Write-Nota "Revisa el indicador 'RabbitMQ conectado' en la interfaz de cada sede."
    } else {
        $conectadas = @($estado | Where-Object { $_.Conectada })
        foreach ($item in $estado) {
            if ($item.Conectada) { Write-Bien ("{0,-4} {1,-10} conectada   (desde {2})" -f $item.Sede, $item.Nombre, $item.Origen) }
            else { Write-Nota ("{0,-4} {1,-10} SIN conectar" -f $item.Sede, $item.Nombre) }
        }
        # Dos instancias con el mismo código de sede (un proceso huérfano, otra PC con esa sede...) se reparten los mensajes.
        $duplicadas = @($estado | Where-Object { $_.Consumidores -gt 1 })
        foreach ($item in $duplicadas) {
            Write-Nota ("{0} tiene {1} consumidores en su cola sede.{0}: hay OTRA INSTANCIA de esa sede conectada (proceso huérfano u otra computadora). RabbitMQ reparte los mensajes entre las dos y se pierden respuestas. Ciérrala (Detener ConviTEC) y vuelve a iniciar." -f $item.Sede, $item.Consumidores)
        }
        if ($duplicadas.Count -eq 0) { Write-Bien "Cada cola sede.{CODIGO} tiene un solo consumidor." }
        $origenes = @($conectadas | ForEach-Object { $_.Origen } | Sort-Object -Unique)
        Write-Host ("    Sedes conectadas: {0} de {1}; direcciones de origen distintas: {2}" -f $conectadas.Count, $estado.Count, $origenes.Count)
        if ($Modo -ne "Local" -and $conectadas.Count -lt $estado.Count) {
            Write-Nota "Hay sedes sin conectar: el sistema sigue funcionando, pero esas sedes no participarán en los pedidos hasta que arranquen."
        } elseif ($Modo -ne "Local") {
            Write-Bien "Todas las sedes de la red están conectadas por RabbitMQ."
        }
        if ($Modo -eq "Local" -and $conectadas.Count -lt $estado.Count) {
            Write-Nota "Alguna sede tarda en conectarse; la reintenta sola cada pocos segundos."
        }
    }

    if (-not $SinNavegador -and $sedesLevantadas.Count -gt 0) {
        Write-Host ""
        Write-Host "Abriendo el navegador (una pestaña por sede de esta PC)..." -ForegroundColor Cyan
        foreach ($sede in $sedesLevantadas) {
            Start-Process $sede.Url
            Start-Sleep -Milliseconds 400   # Mantiene las pestañas en el orden del grafo.
        }
    }

    Write-Host ""
    Write-Host "ConviTEC está corriendo (modo $Modo):" -ForegroundColor Green
    foreach ($sede in $sedesLevantadas) { Write-Host ("    {0,-4} {1,-10} {2}" -f $sede.Sede, $sede.Nombre, $sede.Url) }
    if ($Modo -ne "Sede") { Write-Host "    Panel de RabbitMQ: http://localhost:$PuertoPanel ($UsuarioRabbit / $ClaveRabbit)" }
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

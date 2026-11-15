#!/usr/bin/env bash
# =============================================================================
# Levanta varias sedes de ConviTEC en esta computadora (Linux, macOS o Git Bash en Windows).
#
#   ./run-sedes.sh                         # todas las sedes de data/grafo.json, puertos 5101, 5102, ...
#   ./run-sedes.sh SJO LIM                 # solo esas sedes
#   ./run-sedes.sh --rabbit 192.168.1.50   # broker en otra computadora
#   ./run-sedes.sh --iniciar-rabbit        # docker compose up -d antes de empezar
#
# Opciones: --puerto-inicial N (5101) · --rabbit HOST (localhost) · --iniciar-rabbit · --sin-compilar
#
# Las sedes se leen de data/grafo.json (no hay sedes quemadas); cada una usa el puerto
# puerto-inicial + su posición en el archivo (LIB 5101, ALA 5102, SJO 5103, LIM 5104).
# Se compila UNA vez y se ejecuta la DLL de cada sede en segundo plano; los logs quedan en logs/<SEDE>.log.
# Ctrl+C detiene todas las sedes.
# =============================================================================
set -euo pipefail

RAIZ="$(cd "$(dirname "$0")" && pwd)"
PROYECTO="$RAIZ/src/ConviTEC.Web"
DLL="$PROYECTO/bin/Debug/net8.0/ConviTEC.Web.dll"
GRAFO="$RAIZ/data/grafo.json"

PUERTO_INICIAL=5101
RABBIT_HOST="localhost"
INICIAR_RABBIT=0
COMPILAR=1
SELECCION=()

while [[ $# -gt 0 ]]; do
  case "$1" in
    --puerto-inicial) PUERTO_INICIAL="$2"; shift 2 ;;
    --rabbit) RABBIT_HOST="$2"; shift 2 ;;
    --iniciar-rabbit) INICIAR_RABBIT=1; shift ;;
    --sin-compilar) COMPILAR=0; shift ;;
    -h|--help) sed -n '2,19p' "$0"; exit 0 ;;
    -*) echo "Opción desconocida: $1 (use --help)" >&2; exit 1 ;;
    *) SELECCION+=("$(echo "$1" | tr '[:lower:]' '[:upper:]')"); shift ;;
  esac
done

# ---------------------------------------------------------------- sedes desde grafo.json
[[ -f "$GRAFO" ]] || { echo "No se encontró $GRAFO" >&2; exit 1; }
# La clave "codigo" solo aparece en el arreglo "sedes" de grafo.json.
mapfile -t DECLARADAS < <(grep -o '"codigo"[[:space:]]*:[[:space:]]*"[^"]*"' "$GRAFO" | sed 's/.*"\([^"]*\)"$/\1/' | tr -d '\r')
[[ ${#DECLARADAS[@]} -gt 0 ]] || { echo "data/grafo.json no declara ninguna sede." >&2; exit 1; }
[[ ${#SELECCION[@]} -gt 0 ]] || SELECCION=("${DECLARADAS[@]}")

posicion_de() {
  local i
  for i in "${!DECLARADAS[@]}"; do
    [[ "${DECLARADAS[$i]}" == "$1" ]] && { echo "$i"; return 0; }
  done
  return 1
}
for sede in "${SELECCION[@]}"; do
  posicion_de "$sede" > /dev/null || { echo "La sede '$sede' no está en data/grafo.json. Disponibles: ${DECLARADAS[*]}" >&2; exit 1; }
done

# ---------------------------------------------------------------- RabbitMQ
if [[ $INICIAR_RABBIT -eq 1 ]]; then
  command -v docker > /dev/null || { echo "No se encontró docker." >&2; exit 1; }
  echo "Iniciando RabbitMQ (docker compose up -d)..."
  docker compose -f "$RAIZ/docker-compose.yml" up -d
fi
if ! (exec 3<> "/dev/tcp/$RABBIT_HOST/5672") 2> /dev/null; then
  echo "AVISO: no se pudo conectar a RabbitMQ en $RABBIT_HOST:5672. Las sedes arrancan igual y se conectan solas" \
       "cuando el broker esté disponible (use --iniciar-rabbit o 'docker compose up -d')." >&2
fi

# ---------------------------------------------------------------- compilación (una sola vez)
if [[ $COMPILAR -eq 1 ]]; then
  echo "Compilando ConviTEC.Web..."
  dotnet build "$PROYECTO" -c Debug --nologo -v quiet
fi
[[ -f "$DLL" ]] || { echo "No existe $DLL. Ejecute sin --sin-compilar." >&2; exit 1; }

# ---------------------------------------------------------------- una sede por proceso
mkdir -p "$RAIZ/logs"
PIDS=()
detener() {
  trap - INT TERM EXIT
  echo ""
  echo "Deteniendo sedes..."
  for pid in "${PIDS[@]}"; do kill "$pid" 2> /dev/null || true; done
  wait 2> /dev/null || true
}
trap detener INT TERM EXIT

echo ""
echo "Sedes iniciadas:"
for sede in "${SELECCION[@]}"; do
  puerto=$((PUERTO_INICIAL + $(posicion_de "$sede")))
  dotnet "$DLL" --contentRoot "$PROYECTO" --sede "$sede" --puerto "$puerto" --rabbit "$RABBIT_HOST" \
    > "$RAIZ/logs/$sede.log" 2>&1 &
  PIDS+=($!)
  printf "  %-5s http://localhost:%s   (log: logs/%s.log)\n" "$sede" "$puerto" "$sede"
done
echo ""
echo "Panel de RabbitMQ: http://$RABBIT_HOST:15672 (convitec / convitec)"
echo "Ctrl+C para detener todas las sedes."
wait

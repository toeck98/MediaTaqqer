#!/usr/bin/env bash
# Startet ein gebautes Docker-Image und prüft, ob die App wirklich benutzbar ist.
# Aufruf: scripts/smoke-test.sh <image>
set -euo pipefail

image="${1:?Aufruf: scripts/smoke-test.sh <image>}"
container="$(docker run --detach "$image")"

cleanup() {
  docker rm --force "$container" >/dev/null
}
trap cleanup EXIT

fail() {
  echo "FEHLER: $1" >&2
  docker logs "$container" >&2 || true
  exit 1
}

# Im Netzwerk des Containers abfragen: Läuft dieses Skript selbst in einem Container (CI-Runner), wären
# veröffentlichte Ports unter 127.0.0.1 nicht erreichbar.
fetch() {
  docker run --rm --network "container:$container" curlimages/curl:8.10.1 \
    --silent --show-error --fail --max-time 10 --retry 20 --retry-delay 1 --retry-connrefused "http://127.0.0.1:8080$1"
}

# expect <Pfad> <Text, der in der Antwort stehen muss>
expect() {
  local body
  body="$(fetch "$1")" || fail "$1 ist nicht abrufbar"
  grep --quiet --fixed-strings "$2" <<<"$body" || fail "$1 enthält nicht '$2'"
  echo "ok  $1"
}

expect / "MediaTaqqer"
expect /settings "MediaTaqqer"
expect /health "Healthy"
expect /favicon.svg "<svg"
# Ohne diese Datei lädt die Seite zwar, reagiert aber auf keinen Klick
expect /_framework/blazor.web.js "Blazor"
expect /_content/MudBlazor/MudBlazor.min.js "mud"
expect /_content/MudBlazor/MudBlazor.min.css ".mud-"

health=starting
for _ in $(seq 30); do
  health="$(docker inspect --format '{{.State.Health.Status}}' "$container")"
  [ "$health" = starting ] || break
  sleep 1
done
[ "$health" = healthy ] || fail "HEALTHCHECK meldet '$health'"
echo "ok  HEALTHCHECK"

for tool in "mkvmerge --version" "mkvpropedit --version" "exiftool -ver"; do
  # shellcheck disable=SC2086 # Programm und Argument sollen getrennt werden
  docker exec "$container" $tool >/dev/null || fail "$tool läuft nicht"
  echo "ok  $tool"
done

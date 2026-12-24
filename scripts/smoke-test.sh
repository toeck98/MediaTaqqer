#!/usr/bin/env bash
# Startet ein gebautes Docker-Image und prüft, ob die App wirklich benutzbar ist.
# Aufruf: scripts/smoke-test.sh <image>
set -euo pipefail

image="${1:?Aufruf: scripts/smoke-test.sh <image>}"
container="$(docker run --detach --publish 127.0.0.1::8080 "$image")"
body="$(mktemp)"

cleanup() {
  docker rm --force "$container" >/dev/null
  rm -f "$body"
}
trap cleanup EXIT

fail() {
  echo "FEHLER: $1" >&2
  docker logs "$container" >&2 || true
  exit 1
}

base="http://$(docker port "$container" 8080/tcp | head -n 1)"

for _ in $(seq 60); do
  curl --silent --fail --output /dev/null "$base/" && break
  sleep 0.5
done

# expect <Pfad> <Text, der in der Antwort stehen muss>
expect() {
  curl --silent --show-error --fail --max-time 10 --output "$body" "$base$1" || fail "$1 ist nicht abrufbar"
  grep --quiet --fixed-strings "$2" "$body" || fail "$1 enthält nicht '$2'"
  echo "ok  $1"
}

expect / "MediaTaqqer"
expect /settings "MediaTaqqer"
# Ohne diese Datei lädt die Seite zwar, reagiert aber auf keinen Klick
expect /_framework/blazor.web.js "Blazor"
expect /_content/MudBlazor/MudBlazor.min.js "mud"
expect /_content/MudBlazor/MudBlazor.min.css ".mud-"

for tool in "mkvmerge --version" "mkvpropedit --version" "exiftool -ver"; do
  # shellcheck disable=SC2086 # Programm und Argument sollen getrennt werden
  docker exec "$container" $tool >/dev/null || fail "$tool läuft nicht"
  echo "ok  $tool"
done

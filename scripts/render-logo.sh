#!/usr/bin/env bash
# Renders PNG and ICO brand assets from the SVG masters using a disposable Docker container.
# Zero host dependencies required beyond Docker.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WWWROOT="$ROOT/src/MediaTaqqer/wwwroot"
BRAND="$WWWROOT/brand"

command -v docker >/dev/null 2>&1 || { echo "Fehler: docker wird benötigt." >&2; exit 1; }

echo "Erzeuge Logo-Assets (PNG & ICO) per Docker-Container..."

HOST_UID="$(id -u)"
HOST_GID="$(id -g)"

docker run --rm -e HOST_UID="$HOST_UID" -e HOST_GID="$HOST_GID" -v "$WWWROOT:/work" debian:bookworm-slim bash -euo pipefail -c '
  apt-get update -qq
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq --no-install-recommends librsvg2-bin imagemagick >/dev/null

  TMP=$(mktemp -d)
  trap "rm -rf $TMP" EXIT

  # 1. favicon.ico (16 px aus der kleinen Fassung, 32 & 48 px aus dem Master)
  rsvg-convert -w 16 -h 16 /work/brand/logo-mark-small.svg -o "$TMP/fav-16.png"
  rsvg-convert -w 32 -h 32 /work/brand/logo-mark.svg -o "$TMP/fav-32.png"
  rsvg-convert -w 48 -h 48 /work/brand/logo-mark.svg -o "$TMP/fav-48.png"
  convert "$TMP/fav-16.png" "$TMP/fav-32.png" "$TMP/fav-48.png" /work/favicon.ico

  # 2. favicon.png (32x32)
  cp "$TMP/fav-32.png" /work/favicon.png

  # 3. PWA Icons (Indigo-Kachel mit abgerundeten Ecken)
  rsvg-convert -w 192 -h 192 /work/brand/logo-mark.svg -o /work/brand/icon-192.png
  rsvg-convert -w 512 -h 512 /work/brand/logo-mark.svg -o /work/brand/icon-512.png

  # 4. Full-bleed Indigo-SVG fuer Apple Touch Icon (180x180) & Maskable (512x512, Zeichen in den inneren 78%)
  cat > "$TMP/fullbleed.svg" <<SVG
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="512" height="512">
  <rect width="32" height="32" fill="#3f51b5"/>
  <g transform="translate(3.52 3.52) scale(0.78)">
    <path d="M6 8H18L28 16L18 24H6Z" fill="#fff"/>
    <circle cx="9.5" cy="16" r="1.8" fill="#3f51b5"/>
    <path d="M13.5 16l2.5 2.5 4.2-4.8" fill="none" stroke="#3f51b5" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"/>
  </g>
</svg>
SVG
  rsvg-convert -w 180 -h 180 "$TMP/fullbleed.svg" -o /work/apple-touch-icon.png
  rsvg-convert -w 512 -h 512 "$TMP/fullbleed.svg" -o /work/brand/icon-maskable-512.png

  # 5. GitHub Social Preview (1280x640, #12151c, Wortmarke mittig)
  rsvg-convert -w 830 /work/brand/logo-wordmark-light.svg -o "$TMP/wordmark.png"
  convert -size 1280x640 xc:"#12151c" "$TMP/wordmark.png" -gravity center -composite /work/brand/social-preview.png

  chown "$HOST_UID:$HOST_GID" \
    /work/favicon.ico /work/favicon.png /work/apple-touch-icon.png \
    /work/brand/icon-192.png /work/brand/icon-512.png /work/brand/icon-maskable-512.png /work/brand/social-preview.png
'

echo "Fertig:"
ls -lh "$WWWROOT/favicon.ico" "$WWWROOT/favicon.png" "$WWWROOT/apple-touch-icon.png" \
       "$BRAND/icon-192.png" "$BRAND/icon-512.png" "$BRAND/icon-maskable-512.png" "$BRAND/social-preview.png"

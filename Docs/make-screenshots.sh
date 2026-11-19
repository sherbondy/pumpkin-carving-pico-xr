#!/usr/bin/env bash
# Store screenshots (2560x1440 JPEG, 16:9) in Docs/store/screenshots: seven stills from the
# Editor film, rendered at twice the size and scaled down for clean edges.
#
#   1. Render the film's stills only (no video frames), at 5120x2880:
#        Unity -batchmode -projectPath . -buildTarget Android \
#          -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run \
#          -autopilot film -autopilotCapture /tmp/carve-film \
#          -autopilotNoFrames -autopilotStillSize 5120x2880 -autopilotQuit
#   2. Docs/make-screenshots.sh /tmp/carve-film
#
# Any other still in <capture dir>/stills can be swapped in below (names as in make-media.sh).
# Needs ImageMagick 7 (magick).
set -euo pipefail

CAP="${1:?usage: make-screenshots.sh <capture dir>}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/Docs/store/screenshots"
mkdir -p "$OUT"

shot() { # <still> <name>
  magick "$CAP/stills/$1.png" -filter Lanczos -resize '2560x1440^' -gravity center -extent 2560x1440 \
    -colorspace sRGB -depth 8 -strip -sampling-factor 4:4:4 -quality 94 "$OUT/$2.jpg"
  echo "$2.jpg: $(magick identify -format '%wx%h' "$OUT/$2.jpg"), $(($(stat -f%z "$OUT/$2.jpg" 2>/dev/null || stat -c%s "$OUT/$2.jpg") / 1024)) KB"
}
shot 08b_flame_hover   1-light-it-up        # the lit lantern beside the Light tab, a flame colour under the gaze
shot 03_gouge_region   2-carve-by-hand      # the gouge scooping inside a marked star, a sawn circle beside it
shot 06_autocarve      3-stencil-auto-carve # a classic stencil carving itself
shot 07c_photo_carved  4-photo-design       # a photo carved as a glowing design
shot 09_display_shelf  5-library            # saved pumpkins on display beside the station
shot 10_hollow         6-spooky-hollow      # the lantern out in the immersive Hollow
shot 12_share_photo    7-share              # the Share tab's photo beside the lantern

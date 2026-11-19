#!/usr/bin/env bash
# Builds the store App Poster (2560x1440 JPEG) from an in-game render.
#
#   1. Render the key art in the Editor: a classic jack-o'-lantern, carved and lit in Spooky
#      Hollow, the manor and the moon behind it and the saw floating at its cheek. Rendered at
#      twice the size and scaled down here, for clean edges. Six moments a second apart, since
#      the bats, candles and fireflies drift; pick the one with the clearest sky.
#        Unity -batchmode -projectPath . -buildTarget Android \
#          -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run \
#          -autopilot poster -autopilotCapture /tmp/carve-poster -posterSize 5120x2880 -autopilotQuit
#   2. Docs/make-poster.sh /tmp/carve-poster/poster_1.png
#
# Grades the render (rind lifted, warm bloom on the lantern, moon brightened, a darker left side
# for the title, soft vignette) and sets the Creepster wordmark, tagline and feature line on the
# left. Needs ImageMagick 7 (magick).
set -euo pipefail

IN="${1:?usage: make-poster.sh <render.png> [out.jpg]}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="${2:-$ROOT/Docs/store/app-poster.jpg}"
FONTS="$ROOT/Assets/PumpkinCarving/Fonts"
W="$(mktemp -d)"
trap 'rm -rf "$W"' EXIT
mkdir -p "$(dirname "$OUT")"

LOGO_PT=240        # wordmark size
LOGO_X=585         # centre of the title block
LOGO_Y=560
TAG="Carve your own jack-o'-lantern"
SUB="Mark  ·  Carve  ·  Light  ·  Share"

# ---- 1. Grade the render ------------------------------------------------------------------------
magick "$IN" -filter Lanczos -resize '2560x1440^' -gravity center -extent 2560x1440 -colorspace sRGB "$W/base.png"
# Lift the pumpkin's rind: brighten only warm (red > blue) pixels, so the night stays blue.
magick "$W/base.png" -separate -delete 1 -compose minus_src -composite -level 4%,30% -blur 0x2 "$W/warm.png"
magick "$W/base.png" -modulate 140,118 -gamma 1.12 "$W/bright.png"
magick "$W/base.png" "$W/bright.png" "$W/warm.png" -compose over -composite "$W/base.png"
# Bloom from the brightest warm parts only (the lantern's face, windows, candles; not the moon).
magick "$W/base.png" -channel RGB -level 58%,100% +channel "$W/warm.png" -compose multiply -composite "$W/hi.png"
magick "$W/base.png" \
  \( "$W/hi.png" -blur 0x18 \) -compose screen -composite \
  \( "$W/hi.png" -blur 0x70 -channel RGB -evaluate multiply 0.8 +channel \) -compose screen -composite \
  -modulate 100,112 -sigmoidal-contrast 2.5,45% "$W/graded.png"
# Brighten the moon a touch: bright, neutral (not warm) pixels only.
magick "$W/graded.png" -colorspace gray -level 45%,80% "$W/warm.png" -compose minus_src -composite -blur 0x1.5 "$W/moon.png"
magick "$W/graded.png" \( +clone -level 0%,84% \) "$W/moon.png" -compose over -composite "$W/graded.png"
# A darker left side under the title, and a vignette weighted to the outer edges.
magick -size 1440x1500 -define gradient:direction=east gradient:'rgba(8,3,18,0.72)'-'rgba(8,3,18,0)' \
  -background none -gravity west -extent 2560x1440 "$W/side.png"
magick -size 2560x1440 radial-gradient:black-white -evaluate pow 2.4 -evaluate multiply 0.6 "$W/vigmask.png"
magick -size 2560x1440 xc:'#04010a' "$W/vigmask.png" -alpha off -compose copyopacity -composite "$W/vig.png"
magick "$W/graded.png" "$W/side.png" -compose over -composite "$W/vig.png" -compose over -composite "$W/base.png"

# ---- 2. The wordmark ----------------------------------------------------------------------------
# Creepster on two lines, a candle-lit gradient (hot yellow to ember), a dark rind stroke, a thin
# bright rim along the tops of the letters, a warm glow and a soft drop shadow.
PT=$LOGO_PT
PAD=$((PT / 2))
STROKE=$((PT / 26 + 2))
magick -background black -fill white -font "$FONTS/Creepster-Regular.ttf" -pointsize "$PT" \
  -gravity center -interline-spacing $((-PT * 28 / 100)) label:"CARVE-O'-\nLANTERN" \
  -trim +repage -bordercolor black -border "$PAD" "$W/mask.png"
MW=$(magick identify -format %w "$W/mask.png"); MH=$(magick identify -format %h "$W/mask.png")
H1=$((MH * 45 / 100)); H2=$((MH - H1))
magick \( -size "${MW}x${H1}" gradient:'#fff07a'-'#ffa21c' \) \( -size "${MW}x${H2}" gradient:'#ffa21c'-'#e2480a' \) \
  -append "$W/mask.png" -alpha off -compose copyopacity -composite "$W/fill.png"
magick "$W/mask.png" \( +clone -roll +0+$((STROKE / 2 + 2)) \) -compose minus_src -composite \
  -blur 0x1.2 -level 0,60% "$W/rimmask.png"
magick -size "${MW}x${MH}" xc:'#fffbe0' "$W/rimmask.png" -alpha off -compose copyopacity -composite \
  -channel A -evaluate multiply 0.85 +channel "$W/rim.png"
magick "$W/mask.png" -morphology dilate disk:"$STROKE" "$W/strokemask.png"
magick -size "${MW}x${MH}" xc:'#2a0b02' "$W/strokemask.png" -alpha off -compose copyopacity -composite "$W/stroke.png"
magick "$W/strokemask.png" -blur 0x$((PT / 6)) -level 0,60% "$W/glowmask.png"
magick -size "${MW}x${MH}" xc:'#ff7a10' "$W/glowmask.png" -alpha off -compose copyopacity -composite \
  -channel A -evaluate multiply 0.9 +channel "$W/glow.png"
magick "$W/strokemask.png" -morphology dilate disk:"$STROKE" -blur 0x$((PT / 18)) "$W/shadowmask.png"
magick -size "${MW}x${MH}" xc:'#0a0306' "$W/shadowmask.png" -alpha off -compose copyopacity -composite \
  -channel A -evaluate multiply 0.8 +channel -page +$((STROKE))+$((STROKE * 2)) "$W/shadow.png"
magick -size "${MW}x${MH}" xc:none \
  "$W/glow.png" -compose screen -composite \
  \( "$W/shadow.png" -background none -flatten \) -compose over -composite \
  "$W/stroke.png" -compose over -composite \
  "$W/fill.png" -compose over -composite \
  "$W/rim.png" -compose over -composite \
  "$W/title.png"

# ---- 3. Tagline and feature line, then everything together ----------------------------------------
text() { # <out> <size> <colour> <text>
  magick -background none -font "$FONTS/Fredoka-Medium.ttf" -pointsize "$2" -fill "$3" label:"$4" -trim +repage \
    -bordercolor none -border 30 \
    \( +clone -background '#05010a' -shadow 85x10+0+4 \) +swap -background none -layers merge +repage "$1"
}
text "$W/tag.png" 72 '#fff0d6' "$TAG"
text "$W/sub.png" 48 '#d9c2ee' "$SUB"
TW=$(magick identify -format %w "$W/title.png"); TH=$(magick identify -format %h "$W/title.png")
GW=$(magick identify -format %w "$W/tag.png"); GH=$(magick identify -format %h "$W/tag.png")
SW=$(magick identify -format %w "$W/sub.png")
TX=$((LOGO_X - TW / 2)); TY=$((LOGO_Y - TH / 2))
GX=$((LOGO_X - GW / 2)); GY=$((TY + TH - 70))
SX=$((LOGO_X - SW / 2)); SY=$((GY + GH - 46))
magick "$W/base.png" \
  "$W/title.png" -gravity northwest -geometry +${TX}+${TY} -compose over -composite \
  "$W/tag.png" -geometry +${GX}+${GY} -compose over -composite \
  "$W/sub.png" -geometry +${SX}+${SY} -compose over -composite \
  -depth 8 -strip -sampling-factor 4:4:4 -quality 95 "$OUT"
echo "$OUT: $(magick identify -format '%wx%h' "$OUT"), $(($(stat -f%z "$OUT" 2>/dev/null || stat -c%s "$OUT") / 1024)) KB"

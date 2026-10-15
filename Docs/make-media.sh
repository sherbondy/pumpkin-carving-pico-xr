#!/usr/bin/env bash
# Regenerates the README media in Docs/media from an Editor "film" capture.
#
#   1. Render the frames (fixed 30 fps, 1920x1080) and stills (2560x1440):
#        Unity -batchmode -projectPath . -buildTarget Android \
#          -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run \
#          -autopilot film -autopilotCapture /tmp/carve-film -autopilotQuit
#   2. Docs/make-media.sh /tmp/carve-film
#
# Needs ffmpeg and ImageMagick 7 (magick).
set -euo pipefail

CAP="${1:?usage: make-media.sh <capture dir>}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/Docs/media"
FONTS="$ROOT/Assets/PumpkinCarving/Fonts"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$OUT"

FRAMES=$(ls "$CAP/frames" | wc -l | tr -d ' ')

# Title and end cards over blurred stills from the film.
card() { # <still> <out> <title> <title size> <subtitle> [tagline]
  magick "$1" -resize 1920x1080^ -gravity center -extent 1920x1080 -blur 0x14 -modulate 55,110 \
    \( -size 1920x1080 radial-gradient:'rgba(0,0,0,0)'-'rgba(8,2,16,0.85)' \) -compose over -composite \
    -gravity center \
    -font "$FONTS/Creepster-Regular.ttf" -pointsize "$4" -fill '#2a0a00' -annotate +6-52 "$3" \
    -fill '#ff8c1f' -stroke '#3a1200' -strokewidth 3 -annotate +0-60 "$3" \
    -stroke none -font "$FONTS/Fredoka-Medium.ttf" -pointsize 52 -fill '#fff0d6' -annotate +0+95 "$5" \
    -pointsize 34 -fill '#c9b2dd' -annotate +0+165 "${6:-}" \
    "$2"
}
card "$CAP/stills/01_hero_lantern.png" "$WORK/title.png" "CARVE-O'-LANTERN" 190 \
  "Mixed-reality pumpkin carving for PICO" "Carve  ·  Stencil  ·  Light  ·  Haunt"
card "$CAP/stills/11_hollow_sky.png" "$WORK/end.png" "Happy Halloween!" 150 \
  "Carve-o'-Lantern  ·  PICO OS 6  ·  Unity 6"

# Full walkthrough: title → film → end card, with crossfades.
MAIN=$(python3 -c "print($FRAMES / 30)")
OFF2=$(python3 -c "print(round(3.5 + $MAIN - 0.6 - 0.8, 3))")
ffmpeg -y -loglevel error \
  -loop 1 -framerate 30 -t 3.5 -i "$WORK/title.png" \
  -framerate 30 -i "$CAP/frames/frame_%05d.jpg" \
  -loop 1 -framerate 30 -t 4 -i "$WORK/end.png" \
  -filter_complex "[0:v]format=yuv420p,setsar=1,fade=in:st=0:d=0.7[t];[1:v]format=yuv420p,setsar=1[m];[2:v]format=yuv420p,setsar=1,fade=out:st=3.0:d=1.0[e];[t][m]xfade=transition=fade:duration=0.6:offset=2.9[tm];[tm][e]xfade=transition=fade:duration=0.8:offset=$OFF2,format=yuv420p[out]" \
  -map "[out]" -r 30 -c:v libx264 -preset slower -crf 26 -tune film -profile:v high -pix_fmt yuv420p \
  -movflags +faststart "$OUT/walkthrough.mp4"

# Teaser GIF: highlights, sped up (start frame, end frame, speed).
seg() {
  ffmpeg -y -loglevel error -framerate 30 -start_number "$1" -i "$CAP/frames/frame_%05d.jpg" \
    -vf "trim=end_frame=$(($2 - $1)),setpts=(PTS-STARTPTS)/$3,fps=12,scale=640:-2:flags=lanczos" \
    -c:v libx264 -crf 14 -pix_fmt yuv420p "$WORK/$4.mp4"
  echo "file '$WORK/$4.mp4'" >> "$WORK/list.txt"
}
seg 150 270 2 knife
seg 690 960 4 autocarve
seg 1020 1170 2 lightup
seg 1200 1380 2.2 flames
seg 1585 1660 1 portal
seg 1680 1980 4 hollow
ffmpeg -y -loglevel error -f concat -safe 0 -i "$WORK/list.txt" -c copy "$WORK/teaser.mp4"
ffmpeg -y -loglevel error -i "$WORK/teaser.mp4" \
  -vf "fps=10,scale=560:-2:flags=lanczos,split[s0][s1];[s0]palettegen=max_colors=128:stats_mode=diff[p];[s1][p]paletteuse=dither=sierra2_4a:diff_mode=rectangle" \
  -loop 0 "$OUT/teaser.gif"

# Marquee stills.
still() { magick "$CAP/stills/$1.png" -resize 1600x -strip -quality 86 -sampling-factor 4:2:0 -interlace JPEG "$OUT/$2.jpg"; }
still 01_hero_lantern hero-lantern
still 02_knife_pop carve-knife
still 05_panel_stencils stencil-panel
still 06_autocarve auto-carve
still 08_flame_witchy flame-colours
still 09_portal portal
still 10_hollow spooky-hollow
still 11_hollow_sky hollow-moon

ls -la "$OUT"

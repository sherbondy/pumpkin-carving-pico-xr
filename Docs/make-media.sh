#!/usr/bin/env bash
# Regenerates the README media in Docs/media from an Editor "film" capture.
#
#   1. Render the frames (fixed 30 fps, 1920x1080), stills (2560x1440), segment marks and the
#      Share tab's real exports:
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
MARKS="$CAP/marks.tsv"
# Frame where a segment starts (from the film's marks.tsv: frame, name, caption), and its length
# in seconds (to the next mark, or to the end of the film).
mark() { awk -F'\t' -v n="$1" '$2 == n { print $1; exit }' "$MARKS"; }
dur() {
  awk -F'\t' -v n="$1" -v end="$FRAMES" '
    f != "" && !done { print ($1 - f) / 30; done = 1 }
    $2 == n && f == "" { f = $1 }
    END { if (!done && f != "") print (end - f) / 30 }' "$MARKS"
}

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
  "Mixed-reality pumpkin carving for PICO" "Mark  ·  Carve  ·  Light  ·  Save  ·  Share  ·  Haunt"
card "$CAP/stills/11_hollow_sky.png" "$WORK/end.png" "Happy Halloween!" 150 \
  "Carve-o'-Lantern  ·  PICO OS 6  ·  Unity 6"

# Lower-third captions, faded in and out. A caption starting with "NEW  ·  " gets an orange
# NEW badge above it. Writes drawtext filters for one stream to stdout.
captions() { # <tsv: start seconds, caption> <length seconds> <name>
  local i=0
  while IFS=$'\t' read -r t0 text; do
    [ -z "$text" ] && continue
    i=$((i + 1))
    local new=0
    if [[ "$text" == NEW* ]]; then new=1; text="${text#NEW  ·  }"; fi
    printf '%s' "$text" > "$WORK/$3-$i.txt"
    local a=$(python3 -c "print(round($t0 + 0.35, 3))") b=$(python3 -c "print(round($t0 + 0.35 + $2, 3))")
    local alpha="if(lt(t,$a),0,if(lt(t,$a+0.35),(t-$a)/0.35,if(lt(t,$b-0.45),1,if(lt(t,$b),($b-t)/0.45,0))))"
    if [ $new = 1 ]; then
      printf ",drawtext=fontfile='%s':text='NEW':fontsize=30:fontcolor=0x2a0a00:box=1:boxcolor=0xff8c1f:boxborderw=10:x=72:y=h-218:alpha='%s'" \
        "$FONTS/Fredoka-Medium.ttf" "$alpha"
    fi
    printf ",drawtext=fontfile='%s':textfile='%s':fontsize=46:fontcolor=0xfff0d6:box=1:boxcolor=0x0c0614@0.62:boxborderw=22:x=72:y=h-150:alpha='%s'" \
      "$FONTS/Fredoka-Medium.ttf" "$WORK/$3-$i.txt" "$alpha"
  done < "$1"
}
awk -F'\t' '{ printf "%.3f\t%s\n", $1 / 30, $3 }' "$MARKS" > "$WORK/film-captions.tsv"

# Full walkthrough: title → film → end card, with crossfades.
MAIN=$(python3 -c "print($FRAMES / 30)")
OFF2=$(python3 -c "print(round(3.5 - 0.6 + $MAIN - 0.8, 3))")
cat > "$WORK/walkthrough.filter" <<EOF
[0:v]format=yuv420p,setsar=1,fade=in:st=0:d=0.7[t];
[1:v]format=yuv420p,setsar=1$(captions "$WORK/film-captions.tsv" 3.4 film)[m];
[2:v]format=yuv420p,setsar=1,fade=out:st=3.0:d=1.0[e];
[t][m]xfade=transition=fade:duration=0.6:offset=2.9[tm];
[tm][e]xfade=transition=fade:duration=0.8:offset=$OFF2,format=yuv420p[out]
EOF
ffmpeg -y -loglevel error \
  -loop 1 -framerate 30 -t 3.5 -i "$WORK/title.png" \
  -framerate 30 -i "$CAP/frames/frame_%05d.jpg" \
  -loop 1 -framerate 30 -t 4 -i "$WORK/end.png" \
  -/filter_complex "$WORK/walkthrough.filter" \
  -map "[out]" -r 30 -c:v libx264 -preset slower -crf 27 -tune film -profile:v high -pix_fmt yuv420p \
  -movflags +faststart "$OUT/walkthrough.mp4"

# Highlight clips from the film: <mark> <offset s> <length s> <speed> <clip name> [list].
seg() {
  local start=$(python3 -c "print(int($(mark "$1") + $2 * 30))") len=$(python3 -c "print(int($3 * 30))")
  ffmpeg -y -loglevel error -framerate 30 -start_number "$start" -i "$CAP/frames/frame_%05d.jpg" \
    -vf "trim=end_frame=$len,setpts=(PTS-STARTPTS)/$4,fps=12,scale=720:-2:flags=lanczos" \
    -c:v libx264 -crf 14 -pix_fmt yuv420p "$WORK/$5.mp4"
  echo "file '$WORK/$5.mp4'" >> "$WORK/${6:-list}.txt"
}
gif() { # <list> <out> <width> <fps> <colours>
  ffmpeg -y -loglevel error -f concat -safe 0 -i "$WORK/$1.txt" -c copy "$WORK/$1.mp4"
  ffmpeg -y -loglevel error -i "$WORK/$1.mp4" \
    -vf "fps=$4,scale=$3:-2:flags=lanczos,split[s0][s1];[s0]palettegen=max_colors=$5:stats_mode=diff[p];[s1][p]paletteuse=dither=sierra2_4a:diff_mode=rectangle" \
    -loop 0 "$OUT/$2"
}

# Teaser: the README's hero animation, led by what's new in 1.1.
seg marker 0.4 3.4 2 marker
seg saw 0.3 8.0 3.2 saw
seg gouge 1.0 4.0 2.2 gouge
seg rack 0.0 "$(dur rack)" 1.6 rack
seg kinds 0.0 "$(dur kinds)" 2.2 kinds
seg photo 1.0 "$(python3 -c "print($(dur photo) - 1.0)")" 3.2 photo
seg lightup 1.3 4.6 2 lightup
seg library 0.4 "$(python3 -c "print($(dur library) - 0.4)")" 2.6 library
seg patch 0.0 "$(dur patch)" 1.6 patch
seg hands 0.0 "$(dur hands)" 1.3 hands
gif list teaser.gif 480 10 112

# The new hand tools: marker regions, the sawing knife, the gouge kept inside, and
# the tray the tools snap back into.
seg marker 0.4 "$(python3 -c "print($(dur marker) - 0.4)")" 1.6 t-marker tools
seg saw 0.2 "$(python3 -c "print($(dur saw) - 0.2)")" 2.4 t-saw tools
seg gouge 0.0 "$(dur gouge)" 1.8 t-gouge tools
seg rack 0.0 "$(dur rack)" 1.3 t-rack tools
gif tools tools.gif 520 10 128

# Kinds of pumpkin, a photo design, the Library and its display, and your pumpkins in the Hollow.
seg kinds 0.0 "$(dur kinds)" 1.8 l-kinds collection
seg photo 0.6 "$(python3 -c "print($(dur photo) - 0.6)")" 2.6 l-photo collection
seg library 0.4 "$(python3 -c "print($(dur library) - 0.4)")" 2.0 l-library collection
seg patch 0.0 "$(dur patch)" 1.4 l-patch collection
gif collection collection.gif 520 10 128

# The Share tab: a photo with its flash, the GIF being filmed, the model turning in the preview.
seg share 0.0 "$(python3 -c "print($(dur share) - 0.2)")" 2.2 share-full sharelist
gif sharelist share.gif 560 10 128

# Marquee stills.
still() { magick "$CAP/stills/$1.png" -resize 1600x -strip -quality 86 -sampling-factor 4:2:0 -interlace JPEG "$OUT/$2.jpg"; }
still 01_hero_lantern hero-lantern
still 02a_marker_regions marker-regions
still 02_knife_pop carve-knife
still 05a_tool_held tool-held
still 06_kinds_ghost kinds-ghost
still 07_photo_strip photo-designs
still 07c_photo_carved photo-carved
still 09_display_shelf display-shelf
still 05_panel_stencils stencil-panel
still 06_autocarve auto-carve
still 08_flame_witchy flame-colours
still 08b_flame_hover flame-hover
still 09_portal portal
still 10_hollow spooky-hollow
still 10b_hollow_patch hollow-patch
still 10c_hands hollow-hands
still 10d_spider spider
still 11_hollow_sky hollow-moon
still 12_share_photo share-photo
still 13_share_model share-model
still 14_manor haunted-manor
still 15_apparition window-apparition
still 16_owl owl
still 17_panel_zh panel-chinese

# What the Share tab actually saved during the film: the photo (scaled for the page), the 360°
# GIF and the GLB exactly as exported.
magick "$CAP/exports/share.jpg" -resize 960x -strip -quality 88 "$OUT/export-photo.jpg"
cp "$CAP/exports/share.gif" "$OUT/export-spin.gif"
cp "$CAP/exports/share.glb" "$OUT/jack-o-lantern.glb"

ls -la "$OUT"

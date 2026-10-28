#!/usr/bin/env bash
# Regenerates the README media in Docs/media from an Editor "film" capture.
#
#   1. Render the frames (fixed 30 fps, 1920x1080), stills (2560x1440), segment marks and the
#      Share tab's real exports (-permissionCard adds the launch permission card as a still):
#        Unity -batchmode -projectPath . -buildTarget Android \
#          -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run \
#          -autopilot film -autopilotCapture /tmp/carve-film -autopilotQuit -permissionCard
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
# Frame where a segment starts (from the film's marks.tsv: frame, name, caption).
mark() { awk -F'\t' -v n="$1" '$2 == n { print $1; exit }' "$MARKS"; }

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
  "Mixed-reality pumpkin carving for PICO" "Carve  ·  Stencil  ·  Light  ·  Share  ·  Haunt"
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
printf '0\tNEW  ·  Permissions explained first, over passthrough\n' > "$WORK/perm-captions.tsv"

# Full walkthrough: title → permission card → film → end card, with crossfades.
MAIN=$(python3 -c "print($FRAMES / 30)")
OFF2=$(python3 -c "print(round(3.5 + 3.5 - 0.6 - 0.6, 3))")
OFF3=$(python3 -c "print(round(3.5 + 3.5 - 0.6 + $MAIN - 0.6 - 0.8, 3))")
cat > "$WORK/walkthrough.filter" <<EOF
[0:v]format=yuv420p,setsar=1,fade=in:st=0:d=0.7[t];
[1:v]scale=2880:-2,zoompan=z='1+0.07*on/105':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d=1:s=1920x1080:fps=30$(captions "$WORK/perm-captions.tsv" 2.6 perm),format=yuv420p,setsar=1[p];
[2:v]format=yuv420p,setsar=1$(captions "$WORK/film-captions.tsv" 3.4 film)[m];
[3:v]format=yuv420p,setsar=1,fade=out:st=3.0:d=1.0[e];
[t][p]xfade=transition=fade:duration=0.6:offset=2.9[tp];
[tp][m]xfade=transition=fade:duration=0.6:offset=$OFF2[tpm];
[tpm][e]xfade=transition=fade:duration=0.8:offset=$OFF3,format=yuv420p[out]
EOF
ffmpeg -y -loglevel error \
  -loop 1 -framerate 30 -t 3.5 -i "$WORK/title.png" \
  -loop 1 -framerate 30 -t 3.5 -i "$CAP/stills/00_permission_card.png" \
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

# Teaser: the README's hero animation.
seg knife 1.0 4.0 2 knife
seg autocarve 0.0 8.4 4 autocarve
seg lightup 1.3 4.6 2 lightup
seg flames 0.0 5.4 1.6 flames
seg share 0.2 6.0 2.2 share
seg portal 0.0 2.4 1 portal
seg manor 1.6 4.2 1.4 manor
seg hollow 0.0 8.0 4 hollow
gif list teaser.gif 520 10 128

# The Share tab: a photo with its flash, the GIF being filmed, the model turning in the preview.
SHARE_END=$(python3 -c "print(round(($(mark night) - $(mark share)) / 30 - 0.2, 2))")
seg share 0.0 "$SHARE_END" 2.2 share-full sharelist
gif sharelist share.gif 560 10 128

# Marquee stills.
still() { magick "$CAP/stills/$1.png" -resize 1600x -strip -quality 86 -sampling-factor 4:2:0 -interlace JPEG "$OUT/$2.jpg"; }
still 01_hero_lantern hero-lantern
still 02_knife_pop carve-knife
still 05_panel_stencils stencil-panel
still 06_autocarve auto-carve
still 08_flame_witchy flame-colours
still 08b_flame_hover flame-hover
still 09_portal portal
still 10_hollow spooky-hollow
still 11_hollow_sky hollow-moon
still 12_share_photo share-photo
still 13_share_model share-model
still 14_manor haunted-manor
still 15_apparition window-apparition
still 16_owl owl
still 17_panel_zh panel-chinese
still 00_permission_card permissions

# What the Share tab actually saved during the film: the photo (scaled for the page), the 360°
# GIF and the GLB exactly as exported.
magick "$CAP/exports/share.jpg" -resize 960x -strip -quality 88 "$OUT/export-photo.jpg"
cp "$CAP/exports/share.gif" "$OUT/export-spin.gif"
cp "$CAP/exports/share.glb" "$OUT/jack-o-lantern.glb"

ls -la "$OUT"

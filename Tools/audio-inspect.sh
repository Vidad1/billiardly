#!/usr/bin/env bash
# Inspect sounds without listening: duration, loudness and a picture (waveform + spectrum) for each file.
# Example: Tools/audio-inspect.sh out.png a.mp3 b.mp3 ...
set -euo pipefail
out="$1"; shift
tmp=$(mktemp -d)
i=0
for f in "$@"; do
  name=$(basename "$f")
  dur=$(ffprobe -v error -show_entries format=duration -of csv=p=0 "$f")
  vol=$(ffmpeg -hide_banner -i "$f" -af volumedetect -f null - 2>&1 | grep -E "mean_volume|max_volume" | sed 's/.*\] //' | tr '\n' ' ')
  printf "%-28s %6.2fs  %s\n" "$name" "$dur" "$vol"
  ffmpeg -hide_banner -loglevel error -i "$f" -filter_complex \
    "[0:a]aformat=channel_layouts=mono,showwavespic=s=700x120:colors=0x2a7ab0[w];[0:a]aformat=channel_layouts=mono,showspectrumpic=s=700x160:legend=0:scale=log[s];[w][s]vstack" \
    -frames:v 1 "$tmp/$(printf %03d $i).png"
  i=$((i+1))
done
ffmpeg -hide_banner -loglevel error -pattern_type glob -i "$tmp/*.png" -filter_complex "tile=2x$(( (i+1)/2 )):padding=6:color=white" -frames:v 1 -y "$out"
rm -rf "$tmp"

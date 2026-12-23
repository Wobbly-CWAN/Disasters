#!/bin/sh
# Makes the PNGs the mod embeds from the drawings next to them (needs Inkscape). The menu shows them 44 units wide.
cd "$(dirname "$0")" || exit 1
for f in *.svg; do inkscape "$f" -w 96 -h 96 -o "${f%.svg}.png" </dev/null || exit 1; done

#!/bin/sh
# The client loads the PNGs directly. Keep the editable originals beside this script.
set -eu
cd "$(dirname "$0")"
dest=../../osu.Game/Resources/Textures/FirstRun
mkdir -p "$dest"
rsvg-convert -o "$dest/mixer.png" mixer.svg

#!/usr/bin/env bash
# Builds Common/AssetBundles/asciiworld_fonts_{linux,win,mac}, the UI fonts listed in fonts.json
# (written by tools/make_glyphs.py), with the Unity editor version RimWorld 1.6 runs on. The
# editor needs its Linux, Windows, and Mac build support modules.
#
# Environment:
#   UNITY   the editor (default: ~/Unity/Hub/Editor/2022.3.35f1/Editor/Unity)
set -euo pipefail

HERE=$(cd "$(dirname "$0")" && pwd)
ROOT=$(cd "$HERE/../.." && pwd)
UNITY=${UNITY:-$HOME/Unity/Hub/Editor/2022.3.35f1/Editor/Unity}
[ -x "$UNITY" ] || { echo "no Unity editor at $UNITY"; exit 1; }

rm -rf "$HERE/Assets/Fonts" "$HERE/Build"
mkdir -p "$HERE/Assets/Fonts"
python3 -I - "$HERE/fonts.json" "$ROOT/tools/fonts" "$HERE/Assets/Fonts" <<'PY'
import json, shutil, sys
for f in json.load(open(sys.argv[1]))["fonts"]:
    shutil.copy(f"{sys.argv[2]}/{f['source']}", f"{sys.argv[3]}/{f['asset']}.ttf")
PY

nice -n 19 systemd-run --user --scope -q -p MemoryMax=8G -- \
	"$UNITY" -batchmode -nographics -quit -projectPath "$HERE" \
	-executeMethod BuildFonts.Build -logFile "$HERE/Build.log"

mkdir -p "$ROOT/Common/AssetBundles"
for p in linux win mac; do
	[ -f "$HERE/Build/$p/asciiworld_fonts" ] || { echo "no $p bundle; see $HERE/Build.log"; exit 1; }
	cp "$HERE/Build/$p/asciiworld_fonts" "$ROOT/Common/AssetBundles/asciiworld_fonts_$p"
	echo "built $ROOT/Common/AssetBundles/asciiworld_fonts_$p"
done

#!/usr/bin/env bash
# Builds ASCIIWorld and starts a game with the current build, for playing by hand.
#
# Usage: ./play.sh [version] [game args...]
#   ./play.sh                 1.7, at the main menu
#   ./play.sh 1.6
#   ./play.sh 1.7 -quicktest  straight into a generated colony
#
# Environment (or local.env in this directory, gitignored, for paths on this machine;
# start from local.env.example):
#   RIMWORLD_COPIES    runnable game copies, one dir per version, with steam_appid.txt
#                      removed (see Tests/rimworld-env.sh)
#   RIMWORLD_WORKSHOP  Steam's Workshop content for RimWorld, for the Harmony mod
#   PLAY_OUT         profile, saves, and logs, kept between sessions (default: Tests/out/play)
#   PLAY_FRESH=1     start from an empty profile
#   PLAY_DISPLAY     screen (default: your $DISPLAY, with audio), or, for checking the
#                    script without a window: gamescope (1.6, a private display on the
#                    GPU), offscreen (1.7, or gamescope on 1.6), or xvfb (1.6, software)
#
# The game runs in a window on your display, in isolation: its own HOME and data
# folder under PLAY_OUT/<version>/, without Steam (see Tests/rimworld-env.sh). The
# mod is linked into the copy's Mods/ folder while the game runs.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")" && pwd)
VERSION=1.7
if [ $# -gt 0 ] && [[ $1 =~ ^1\.[0-9]+$ ]]; then
	VERSION=$1
	shift
fi
PLAY_OUT=${PLAY_OUT:-$ROOT/Tests/out/play}

source "$ROOT/Tests/rimworld-env.sh"

WORKSHOP=${RIMWORLD_WORKSHOP:?Set RIMWORLD_WORKSHOP (in the environment or local.env) to Steam\'s steamapps/workshop/content/294100}
export RIMWORLD_WORKSHOP

# Mods to activate after Core, in load order, as packageId=path. Add dependencies here
# and any other mods the current work is being tried with.
MODS=(
	"brrainz.harmony=$WORKSHOP/2009463077"
	"sparr.asciiworld=$ROOT"
)

nice -n 19 dotnet build -c Release -v quiet -nologo "$ROOT/Source/ASCIIWorld/ASCIIWorld.csproj"

copy=$(rw_copy "$VERSION")
copyname=$(basename "$copy")
run=$PLAY_OUT/$copyname
[ "${PLAY_FRESH:-0}" = 1 ] && rm -rf "$run"

trap rw_cleanup EXIT
rw_prepare "$copy" "$run" "${MODS[@]}"
echo "RimWorld $copyname with: ${MODS[*]%%=*}"
echo "saves in $run/data/Saves, log in $run/Player.log after exit"
status=0
rw_launch "$copy" "$run" "${PLAY_DISPLAY:-screen}" 0 -savedatafolder="$run/data" "$@" || status=$?
exit "$status"

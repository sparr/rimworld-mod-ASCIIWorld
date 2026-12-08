#!/usr/bin/env bash
# Runs ASCIIWorld's tests: a build, stage 2 (unit tests, which also check the rule Defs
# against vanilla Defs), and stage 4 (in a running game) for each target version, in that
# order, stopping at the first failure.
#
# Usage: ./test.sh [1.7] [1.6]        (default: 1.7)
#        ./test.sh 1.7.5028           (a full version: that copy, not the newest)
#
# Environment (or local.env in this directory, gitignored, for paths on this machine;
# start from local.env.example):
#   RIMWORLD_COPIES      runnable game copies, one dir per version, with steam_appid.txt
#                        removed; stage 2 reads their Defs and Assembly-CSharp.dll, and
#                        stage 4 runs them (see Tests/rimworld-env.sh)
#   RIMWORLD_WORKSHOP    Steam's Workshop content for RimWorld (steamapps/workshop/content/
#                        294100), for the Harmony mod (2009463077) and the COMPAT mods
#   COMPAT=1             also run the map tests with the mods in Tests/compat-mods.txt
#                        loaded, reported apart (Tests/out/<version>/compat/); their
#                        failures are listed but do not fail the run. The run also
#                        screenshots the windows those mods add (ModWindowTests.cs)
#   COMPAT_ONLY=1        with COMPAT=1, skip the runs without other mods
#   COMPAT_LIST=<file>   another mod list for COMPAT runs, such as Tests/compat-ui-mods.txt;
#                        its output goes to Tests/out/<version>/compat-<file's name>/. A mod
#                        whose About.xml lists only versions newer than the game is left out
#   TEST_OUT             run output (default: Tests/out)
#   GAME_TIMEOUT         seconds before a game run is killed (default: 600)
#   SKIP_GAME=1          skip stage 4
#   HEADLESS=1           run 1.7 with -Headless (no rendering, so no screenshots). By
#                        default 1.7 renders offscreen on the GPU, and 1.6 on the GPU
#                        in headless gamescope (on Xvfb with software GL without it).
#
# Stage 4 never touches the real profile or Steam; see Tests/rimworld-env.sh.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")" && pwd)
OUT=${TEST_OUT:-$ROOT/Tests/out}
GAME_TIMEOUT=${GAME_TIMEOUT:-600}
VERSIONS=("$@")
[ ${#VERSIONS[@]} -gt 0 ] || VERSIONS=(1.7)

source "$ROOT/Tests/rimworld-env.sh"
export RIMWORLD_COPIES=${RIMWORLD_COPIES:?Set RIMWORLD_COPIES (in the environment or local.env) to a directory of runnable game copies, one per version, with steam_appid.txt removed}
export RIMWORLD_WORKSHOP=${RIMWORLD_WORKSHOP:?Set RIMWORLD_WORKSHOP (in the environment or local.env) to Steam\'s steamapps/workshop/content/294100}
HARMONY=$RIMWORLD_WORKSHOP/2009463077

echo "== build"
nice -n 19 dotnet build -c Release -v quiet -nologo "$ROOT/Source/ASCIIWorld/ASCIIWorld.csproj"
nice -n 19 dotnet build -c Release -v quiet -nologo "$ROOT/Tests/ASCIIWorld.GameTests/Source/ASCIIWorld.GameTests.csproj"

echo "== stage 2: unit tests"
nice -n 19 dotnet test -v quiet -nologo "$ROOT/Tests/ASCIIWorld.Tests"

[ "${SKIP_GAME:-0}" = 1 ] && { echo "skipping stage 4"; exit 0; }

trap rw_cleanup EXIT

MODS=(
	"brrainz.harmony=$HARMONY"
	"sparr.asciiworld=$ROOT"
	"sparr.asciiworld.gametests=$ROOT/Tests/ASCIIWorld.GameTests"
)

# One game run: links the mods into the copy for the run, launches it with the game
# arguments, its data folder, and its report path, and fails unless the run left Steam alone
# and wrote run/report.json. Usage: run_once <copy> <run dir> <display mode> <mod>... -- <arg>...
run_once() {
	local copy=$1 run=$2 mode=$3 status=0 mods=()
	shift 3
	while [ "$1" != -- ]; do
		mods+=("$1")
		shift
	done
	shift
	rw_prepare "$copy" "$run" "${mods[@]}"
	rw_launch "$copy" "$run" "$mode" "$GAME_TIMEOUT" \
		"$@" -savedatafolder="$run/data" -asciiworldtest="$run/report.json" || status=$?
	rw_cleanup
	[ "$rw_steam_ok" = 1 ] || return 1
	if [ ! -f "$run/report.json" ]; then
		echo "FAIL no report (game exit status $status); see $run/Player.log"
		return 1
	fi
}

run_game() {
	local v=$1 copy run
	copy=$(rw_copy "$v")
	run=$OUT/$(basename "$copy")
	echo "== stage 4: $(basename "$copy")"
	rm -rf "$run"
	# Screenshots need rendering: 1.7 renders offscreen, 1.6 in headless gamescope.
	local mode=offscreen
	[ "${HEADLESS:-0}" = 1 ] && mode=headless
	run_once "$copy" "$run" "$mode" "${MODS[@]}" -- -quicktest || return 1
	check_report "$run/report.json" || return 1
	# A second, short run without -quicktest stops at the main menu for its screenshot.
	if [ "${HEADLESS:-0}" != 1 ]; then
		echo "== stage 4, main menu: $(basename "$copy")"
		run_once "$copy" "$run/menu" offscreen "${MODS[@]}" -- || return 1
		check_report "$run/menu/report.json" || return 1
	fi
	ls "$run/screenshots" 2>/dev/null | sed 's/^/screenshot: /' || true
}

check_report() {
	python3 -I - "$1" <<-'EOF'
		import json, sys
		r = json.load(open(sys.argv[1]))
		skipped = 0
		for t in r["results"]:
		    if not t["passed"]:
		        print(f"FAIL {t['stage']} {t['name']}: {t['message']}")
		    elif t.get("skipped"):
		        skipped += 1
		        print(f"SKIP {t['stage']} {t['name']}: {t['message']}")
		note = f", {skipped} skipped" if skipped else ""
		print(f"{r['gameVersion']}: {r['total'] - r['failed']}/{r['total']} passed{note} ({r['finishedBy']})")
		sys.exit(0 if r["passed"] else 1)
	EOF
}

# The map tests with other mods loaded (Tests/compat-mods.txt), between Harmony and
# ASCIIWorld; failed checks are listed for the compatibility notes, not treated as failures,
# but a run that writes no report fails.
run_compat() {
	local v=$1 copy run mods=("brrainz.harmony=$HARMONY") id pkg list=${COMPAT_LIST:-$ROOT/Tests/compat-mods.txt} name=compat
	[ -z "${COMPAT_LIST:-}" ] || name=compat-$(basename "$COMPAT_LIST" .txt | sed 's/^compat-//')
	local major oldest
	major=$(cut -d. -f1-2 <<< "$v")
	while read -r id pkg; do
		[[ -z $id || $id == \#* ]] && continue
		[ -d "$RIMWORLD_WORKSHOP/$id" ] || { echo "compat: $id ($pkg) is not in $RIMWORLD_WORKSHOP; skipped"; continue; }
		# A mod made only for later versions than this one (its oldest supported version is newer) is
		# skipped; one made for earlier versions runs, as players run such mods past the warning.
		oldest=$(sed -n '/<supportedVersions>/,/<\/supportedVersions>/s/.*<li>\([0-9.]*\)<\/li>.*/\1/p' \
			"$RIMWORLD_WORKSHOP/$id/About/About.xml" | sort -V | head -n 1)
		if [ -n "$oldest" ] && [ "$(printf '%s\n' "$oldest" "$major" | sort -V | head -n 1)" != "$oldest" ]; then
			echo "compat: $id ($pkg) supports $oldest and later, not $major; skipped"
			continue
		fi
		mods+=("$pkg=$RIMWORLD_WORKSHOP/$id")
	done < "$list"
	mods+=("sparr.asciiworld=$ROOT" "sparr.asciiworld.gametests=$ROOT/Tests/ASCIIWorld.GameTests")
	copy=$(rw_copy "$v")
	run=$OUT/$(basename "$copy")/$name
	echo "== stage 4, with other mods: $(basename "$copy") (${#mods[@]} mods)"
	rm -rf "$run"
	run_once "$copy" "$run" offscreen "${mods[@]}" -- -quicktest || return 1
	check_report "$run/report.json" || echo "compat: failures above, with other mods loaded"
	return 0
}

for v in "${VERSIONS[@]}"; do
	[ "${COMPAT:-0}" = 1 ] && [ "${COMPAT_ONLY:-0}" = 1 ] || run_game "$v"
	[ "${COMPAT:-0}" = 1 ] && run_compat "$v"
done
echo "== all tests passed"

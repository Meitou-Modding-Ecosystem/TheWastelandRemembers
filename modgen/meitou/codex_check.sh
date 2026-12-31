#!/usr/bin/env bash
# Every check this repository runs, offline, for an assistant working from a snapshot (CODEX_BRIEF.md section 4):
#   1. builds the mod DLL against Meitou 0.17.3 (reference files only: 0.25.0 is the oldest release it runs on) into LivingWastelandMeitou/, as a release does;
#   2. release_check.sh against each bundled release: both mods compile, every setting loads, RefCheck on the built DLLs (members and
#      engine assembly versions; RefCheck/check_versions.sh proves the version check on a real DLL), unit tests,
#      world tests (the real Rivalry Core included);
#   3. the Python tests of the data compiler;
#   4. the text checks on content/*.json: valid JSON, detrope.py --check and contractions.py --check (both REWRITE every content file
#      without --check: never run them bare).
#
#   modgen/meitou/codex_check.sh                    # bundled releases (meitou-releases/ beside the snapshot's modgen folder)
#   CACHE=<dir> modgen/meitou/codex_check.sh v0.22.1 # another folder of release DLLs, or given tags (downloads what's missing)
#
# Needs the .NET 10 and 11 SDKs, python3 and unzip. Missing releases are downloaded with curl.
# TWR_GAME_DATA=<private masters> also checks dialogue in the built mod. Set TWR_TALK_MOD to reuse a scratch build.
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
MODGEN="$(cd "$HERE/.." && pwd)"
DOTNET="${DOTNET:-dotnet}"
export CACHE="${CACHE:-$(cd "$MODGEN/.." && pwd)/meitou-releases}"
export DOTNET DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
tags=("$@")
[ ${#tags[@]} -gt 0 ] || tags=(v0.59.2 v0.58.0 v0.25.0)
fail=0

# Each world-test run checks both directions against the actual previous Steam DLL when it is in the release cache.
# A provided path or a release check requiring rollback must fail visibly if the file is missing.
export TWR_PREVIOUS_STEAM_BUILD="${TWR_PREVIOUS_STEAM_BUILD:-20261203cd3}"
rollback_candidate="${TWR_PREVIOUS_STEAM_DLL:-$CACHE/twr-steam-$TWR_PREVIOUS_STEAM_BUILD/LivingWastelandMeitou.dll}"
if [ -f "$rollback_candidate" ]; then
  export TWR_PREVIOUS_STEAM_DLL="$rollback_candidate"
  echo "== Save rollback: helper $TWR_PREVIOUS_STEAM_BUILD ($rollback_candidate)"
  echo "   SHA-256: $(sha256sum "$rollback_candidate" | cut -d' ' -f1)"
elif [ -n "${TWR_PREVIOUS_STEAM_DLL:-}" ] || [ "${TWR_REQUIRE_ROLLBACK:-0}" = 1 ]; then
  echo "FAIL: save rollback requires $rollback_candidate"
  exit 2
else
  echo "== Save rollback: previous Steam DLL unavailable at $rollback_candidate"
  echo "   Running current save fixtures only. Use TWR_REQUIRE_ROLLBACK=1 for a release."
fi

echo "== 1. the mod DLL, built against Meitou 0.17.3"
if [ ! -f "$CACHE/0.17.3/MeitouClient.dll" ]; then echo "FAIL: no Meitou 0.17.3 DLLs in $CACHE/0.17.3"; exit 2; fi
OUT="$(mktemp -d)"
if [ -n "${TWR_GAME_DATA:-}" ]; then
  export TWR_GAME_DATA
  if [ -z "${TWR_TALK_MOD:-}" ]; then
    echo "== Build the dialogue fixtures from the private game data"
    if ! python3 "$MODGEN/build_mod.py" "$TWR_GAME_DATA" --target meitou --single --release --out "$OUT/talk" >"$OUT/talk-build.log" 2>&1; then
      tail -15 "$OUT/talk-build.log"
      exit 1
    fi
    export TWR_TALK_MOD="$OUT/talk/LivingWasteland/LivingWasteland.mod"
  else
    export TWR_TALK_MOD
  fi
else
  echo "== Built Talk To checks skipped (TWR_GAME_DATA unset)"
fi
for p in LivingWastelandMeitou; do                                    # the settings check loads the built DLL
  if "$DOTNET" build "$HERE/$p/$p.csproj" -c Release --no-incremental -p:MeitouDir="$CACHE/0.17.3" -o "$OUT/$p" >"$OUT/$p.log" 2>&1; then
    cp "$OUT/$p/$p.dll" "$HERE/$p/$p.dll"
    echo "   $p built ($(grep -cE ': warning CS' "$OUT/$p.log") warning lines)"
  else
    grep -E ": error CS" "$OUT/$p.log" | sort -u | head -20; echo "FAIL: $p does not build"; exit 1
  fi
done
rm -rf "$HERE/SettingsCheck/bin" "$HERE/SettingsCheck/obj"      # it copies the DLLs at build time: an earlier build can lack them

echo "== 2. release checks"
for t in "${tags[@]}"; do
  "$HERE/release_check.sh" "$t" || fail=1
done

echo "== 2b. RefCheck's engine-version check on a real DLL (RefCheck/check_versions.sh)"
"$HERE/RefCheck/check_versions.sh" 0.24.0 0.23.2 || fail=1
"$HERE/RefCheck/check_classes.sh" || fail=1

echo "== 3. data compiler, packaging and log collector tests (python; with TWR_GAME_DATA also outlaw zones against the game data)"
pyfail=0; mkdir -p "$OUT/py"
for f in "$MODGEN"/test_*.py; do   # every test file, each on its own (at once); one that holds no tests fails too
  n=$(basename "$f" .py)
  ( (cd "$MODGEN" && python3 -m unittest -q "$n") >"$OUT/py/$n.log" 2>&1 && ! grep -qE "^Ran 0 tests" "$OUT/py/$n.log" || touch "$OUT/py/$n.failed" ) &
done; wait
for f in "$OUT"/py/*.failed; do [ -e "$f" ] || continue; pyfail=1; n=$(basename "$f" .failed); echo "   FAILED: $n"; tail -15 "$OUT/py/$n.log"; done
[ $pyfail -eq 0 ] && echo "   passed ($(ls "$OUT"/py/*.log | wc -l) files)" || fail=1

echo "== 4. text checks (content/*.json)"
bad=0
for f in "$MODGEN"/content/*.json; do
  python3 -c "import json,sys; json.load(open(sys.argv[1], encoding='utf-8'))" "$f" 2>/dev/null || { echo "   not valid JSON: $(basename "$f")"; bad=1; }
done
[ $bad -eq 0 ] && echo "   every content file is valid JSON" || fail=1
echo "   listener_check.py (lines that don't fit who hears them; IMMERSION_AUDIT.md):"
if (cd "$MODGEN" && python3 listener_check.py >"$OUT/listener.log" 2>&1); then tail -1 "$OUT/listener.log" | sed 's/^/      /'; else grep -v "^ok " "$OUT/listener.log" | head -15 | sed 's/^/      /'; fail=1; fi
echo "   detrope.py --check (trailing punchlines; a share, not a pass/fail):"
(cd "$MODGEN" && python3 detrope.py --check | tail -1 | sed 's/^/      /')
echo "   contractions.py --check (lines a voice would contract; new lines should add none):"
(cd "$MODGEN" && python3 contractions.py --check | sed 's/^/      /' | head -12)

[ $fail -eq 0 ] && echo "ALL PASS (a build and tests, not a play test)" || echo "FAIL: see above"
exit $fail

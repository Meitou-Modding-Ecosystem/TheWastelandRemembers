#!/usr/bin/env bash
# Is a Meitou release safe for our code mods? Builds both mods against it, loads our shipped DLLs through the settings check, runs the
# unit tests and the world tests (the mod's systems in synthetic worlds, against that release). For sessions (needs the .NET 10 and 11 SDKs on PATH, or DOTNET=<path to dotnet>); the user does not run this.
#
#   modgen/meitou/release_check.sh                 # the newest full release
#   modgen/meitou/release_check.sh v0.17.5         # a given tag (nightlies too: v0.17.5-nightly.20261112)
#   modgen/meitou/release_check.sh --probe-game-version v0.28.0-nightly.YYYYMMDD # test a blocked engine without changing either manifest
#   CACHE=/some/dir modgen/meitou/release_check.sh # where release DLLs are kept (default: a temp folder)
#
# Exit 0 and "PASS" when everything held. The shipped DLLs are not changed (builds go to a scratch output folder).
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
DOTNET="${DOTNET:-dotnet}"
CACHE="${CACHE:-${TMPDIR:-/tmp}/meitou-releases}"
REPO=https://github.com/VlcekM/MeitouClient
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

probe=0
if [ "${1:-}" = --probe-game-version ]; then
  [ "$#" -eq 2 ] || { echo "Usage: $0 --probe-game-version <published Meitou tag>"; exit 2; }
  probe=1
  shift
fi
TAG="${1:-}"
if [ -z "$TAG" ]; then
  TAG=$(git ls-remote --tags "$REPO" | grep -oE 'refs/tags/v[0-9]+\.[0-9]+\.[0-9]+$' | sed 's|refs/tags/||' | sort -V | tail -1)
fi
[ -n "$TAG" ] || { echo "could not find a release tag"; exit 2; }
VER="${TAG#v}"
DIR="$CACHE/$VER"
echo "== Meitou $TAG"

if [ ! -f "$DIR/MeitouClient.dll" ]; then
  mkdir -p "$DIR"
  if ! curl -fsSL -o "$DIR/m.zip" "$REPO/releases/download/$TAG/Meitou-$VER-win-x64.zip"; then
    echo "FAIL: no win-x64 zip for $TAG"; exit 2
  fi
  unzip -qjo "$DIR/m.zip" '*/MeitouClient.dll' '*/Meitou.Simulation.dll' '*/Meitou.Core.dll' '*/Meitou.Data.dll' '*/0Harmony.dll' -d "$DIR" || { echo "FAIL: unexpected zip layout"; exit 2; }
  # newer releases' simulation needs Silk.NET's core types (0.22.2 nightlies from 20261122.2); the world tests load it from here
  unzip -qjo "$DIR/m.zip" '*/Silk.NET.Core.dll' '*/Silk.NET.Maths.dll' -d "$DIR" 2>/dev/null || true
  unzip -qjo "$DIR/m.zip" '*/BepuPhysics.dll' '*/BepuUtilities.dll' '*/CoreMathSharp.dll' '*/StbImageSharp.dll' -d "$DIR" 2>/dev/null || true
  rm -f "$DIR/m.zip"
fi

# The release's own target framework decides how we compile against it (a .NET 11 release's DLLs need net11.0 to compile against).
TFM=net10.0
if strings "$DIR/MeitouClient.dll" | grep -q "NETCoreApp,Version=v11"; then TFM=net11.0; fi
echo "   its runtime: $TFM"
# the manifests' gameVersion range must let this release load (Meitou refuses a mod outside it, whatever its code)
blocked=0
for m in LivingWastelandMeitou; do
  range=$(python3 -c "import json,sys;print(json.load(open(sys.argv[1])).get('gameVersion',''))" "$HERE/$m/meitou.json")
  if ! python3 - "$range" "${VER%%-*}" <<'PY'
import sys, re
rng, ver = sys.argv[1], tuple(int(x) for x in sys.argv[2].split('.'))
ok = True
for op, v in re.findall(r'(>=|<=|<|>|=)\s*([0-9.]+)', rng):
    v = tuple(int(x) for x in v.split('.'))
    ok &= {'>=': ver >= v, '<=': ver <= v, '<': ver < v, '>': ver > v, '=': ver == v}[op]
sys.exit(0 if ok else 1)
PY
  then
    if [ "$probe" -eq 0 ]; then
      echo "FAIL: $m's meitou.json gameVersion \"$range\" does not allow $VER"
      exit 1
    fi
    blocked=1
    echo "   PROBE: $m's manifest still blocks $VER (\"$range\")"
  else
    echo "   $m manifest: \"$range\" allows $VER"
  fi
done

fail=0
OUT="$(mktemp -d)"
for p in LivingWastelandMeitou; do
  log="$OUT/$p.log"
  "$DOTNET" build "$HERE/$p/$p.csproj" -c Release --no-incremental -p:MeitouDir="$DIR" -p:MeitouTfm="$TFM" -o "$OUT/$p" >"$log" 2>&1
  errs=$(grep -cE ": error CS" "$log"); warns=$(grep -E ": warning CS" "$log" | sort -u | wc -l)
  if [ "$errs" -gt 0 ] || ! grep -q "Build succeeded" "$log"; then
    echo "   $p: does NOT compile against $TAG:"; grep -oE "[A-Za-z]+\.cs\([0-9,]+\): error [A-Z0-9]+: [^[]+" "$log" | sort -u | head -10 | sed 's/^/      /'
    fail=1
  else
    echo "   $p: compiles ($warns warnings)"
  fi
done

# Our shipped DLLs (built against the oldest supported release) loaded the way the game loads them; settings built as AddSettings does.
if [ "$TFM" = net11.0 ]; then
  if "$DOTNET" run --project "$HERE/SettingsCheck/SettingsCheck.csproj" -c Release -p:MeitouDir="$DIR" >"$OUT/settings.log" 2>&1; then
    sed -n 's/^/   settings: /p' "$OUT/settings.log" | grep -E "OK|THROWS"
  else
    echo "   settings check FAILED:"; grep -E "THROWS|rror" "$OUT/settings.log" | head -5 | sed 's/^/      /'; fail=1
  fi
else
  echo "   settings check skipped (it runs on net11.0 releases)"
fi

# The shipped DLL's engine calls, by name and parameter types (RefCheck): a signature this release changed breaks only the built DLL, at
# run time, and compiling cannot see it (seen in play: 0.21's Inventory.Add gained an optional parameter; keepsakes failed).
for p in LivingWastelandMeitou; do
  log="$OUT/$p-refs.log"
  if "$DOTNET" run --project "$HERE/RefCheck/RefCheck.csproj" -c Release -- "$HERE/$p/$p.dll" "$DIR" >"$log" 2>&1; then
    echo "   shipped $p: $(tail -1 "$log")"
  else
    echo "   shipped $p failed the engine reference check:"
    grep -E "MISSING|TOO NEW|rror" "$log" | head -10 | sed 's/^/      /'
    fail=1
  fi
done

if "$DOTNET" test "$HERE/LivingWastelandMeitou.Tests/LivingWastelandMeitou.Tests.csproj" -c Release >"$OUT/tests.log" 2>&1; then
  grep -oE "Passed: +[0-9]+" "$OUT/tests.log" | head -1 | sed 's/^/   unit tests: /'
else
  echo "   unit tests FAILED"; grep -E "Failed |error" "$OUT/tests.log" | head -5 | sed 's/^/      /'; fail=1
fi
# the real Rivalry Core for the party-claim world tests (RealRivalryCoreWorldTests): a pinned, published RivalryCore build, checked against
# its SHA-256. It targets .NET 11, so only net11.0 releases run them; a failed download skips them with a note, it never fails the check.
# 0.6.7 is the port to Meitou 0.22.2 (its engine references are 0.22.2's); releases before 0.22.2 keep 0.6.0.
if [ "$(printf '%s\n' 0.24.5 "${VER%%-*}" | sort -V | head -1)" = 0.24.5 ]; then
  # Rivalry Core 0.6.11 requires Meitou 0.24.5 or later.
  RIVALRY_TAG=rivalry-core-v0.6.11
  RIVALRY_ZIP=RivalryCore-0.6.11.zip
  RIVALRY_SHA=430c3a4bd0b076d26ab6c1b01cfac6b6fc2b32e5f090ed01eb8f3f11b290bcd1
elif [ "$(printf '%s\n' 0.23.0 "${VER%%-*}" | sort -V | head -1)" = 0.23.0 ]; then
  # 0.6.8 is built on Meitou 0.23.0 (engine 50673ec)
  RIVALRY_TAG=rivalry-core-v0.6.8
  RIVALRY_ZIP=RivalryCore-0.6.8.zip
  RIVALRY_SHA=1bb6321dc2ef0132c3416e50de4f0c9cf2340893b3609a50454371a87c8cfe35
elif [ "$(printf '%s\n' 0.22.2 "${VER%%-*}" | sort -V | head -1)" = 0.22.2 ]; then
  RIVALRY_TAG=rivalry-core-v0.6.7
  RIVALRY_ZIP=RivalryCore-0.6.7.zip
  RIVALRY_SHA=e503ddf5d959448d8f13735dbd712c738d1fde0d3245b167345dfdfa466575d7
else
  RIVALRY_TAG=rivalry-core-v0.6.0
  RIVALRY_ZIP=RivalryCore-0.6.0.zip
  RIVALRY_SHA=f2e90568678b6a8803d78ac3f254c172e024a2ebecbbc15ae1c157aaa4ebabd4
fi
unset RIVALRY_CORE_DIR
if [ "$TFM" = net11.0 ]; then
  RDIR="$CACHE/$RIVALRY_TAG"
  if [ ! -f "$RDIR/RivalryCore/RivalryCore.dll" ]; then
    mkdir -p "$RDIR"
    if curl -fsSL -o "$RDIR/$RIVALRY_ZIP" "https://github.com/Meitou-Modding-Ecosystem/RivalryCore/releases/download/$RIVALRY_TAG/$RIVALRY_ZIP" \
      && echo "$RIVALRY_SHA  $RDIR/$RIVALRY_ZIP" | sha256sum -c --quiet - 2>/dev/null; then
      unzip -qo "$RDIR/$RIVALRY_ZIP" -d "$RDIR"
    else
      rm -rf "$RDIR"
    fi
  fi
  if [ -f "$RDIR/RivalryCore/RivalryCore.dll" ]; then
    export RIVALRY_CORE_DIR="$RDIR/RivalryCore"; echo "   Rivalry Core: $RIVALRY_TAG (checksum verified) for the party-claim world tests"
  else
    echo "   Rivalry Core: $RIVALRY_TAG not available (download or checksum failed); its world tests skipped"
  fi
fi
# Compile the fixtures with the client's real types, then run them with the same floor-built helper we ship.
# Building the helper against each client above still catches source incompatibilities.
world_project="$HERE/LivingWastelandMeitou.WorldTests/LivingWastelandMeitou.WorldTests.csproj"
world_args=(-c Release -p:MeitouDir="$DIR" -p:MeitouTfm="$TFM" -o "$OUT/world")
shipped_helper="$HERE/LivingWastelandMeitou/LivingWastelandMeitou.dll"
world_logger=()
if [ -n "${TWR_TALK_MOD:-}" ]; then
  world_logger=(--logger "console;verbosity=detailed")
fi
if "$DOTNET" build "$world_project" "${world_args[@]}" >"$OUT/worldtests.log" 2>&1 &&
  cp "$shipped_helper" "$OUT/world/LivingWastelandMeitou.dll" >>"$OUT/worldtests.log" 2>&1 &&
  TWR_SHIPPED_HELPER_DLL="$shipped_helper" \
  "$DOTNET" test "$world_project" "${world_args[@]}" --no-build "${world_logger[@]}" >>"$OUT/worldtests.log" 2>&1; then
  echo "   world tests use the shipped floor-built helper"
  grep -oE "Passed: +[0-9]+" "$OUT/worldtests.log" | head -1 | sed 's/^/   world tests: /'
  skipped=$(grep -oE "Skipped: +[0-9]+" "$OUT/worldtests.log" | head -1 | grep -oE "[0-9]+")      # tests this release, or a missing DLL or setting, can't run
  [ "${skipped:-0}" -gt 0 ] && { echo "   world tests not run here: $skipped"
    grep -oE "^ *(Skipped|\[SKIP\]) +[A-Za-z]+Tests|[A-Za-z]+Tests\.[^ ]* \[SKIP\]" "$OUT/worldtests.log" | grep -oE "[A-Za-z]+Tests" | sort | uniq -c | sort -rn | head -12 | sed 's/^/     /'; }
else
  echo "   world tests FAILED"; grep -E "\[FAIL\]|Failed |error" "$OUT/worldtests.log" | head -5 | sed 's/^/      /'; fail=1
fi

if [ -n "${TWR_TALK_MOD:-}" ]; then
  grep -F "TWR Talk To:" "$OUT/worldtests.log" | sed 's/^ */   /'
fi

rm -rf "$OUT"
if [ "$fail" -ne 0 ]; then
  echo "FAIL: see above"
elif [ "$blocked" -eq 1 ]; then
  echo "PROBE PASS: $TAG passed build, reference and world checks. The published manifests still block it."
else
  echo "PASS: $TAG is safe for our mods (as far as building and loading tell; not a play test)"
fi
exit $fail

#!/usr/bin/env bash
# RefCheck on a class the engine no longer has, or that moved to another file: both fail at load, and both used to be skipped as "not an
# engine type". Uses a made-up engine file, so it needs no release: a mod is built against the full one and checked against two others.
#   modgen/meitou/RefCheck/check_classes.sh
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"; DOTNET="${DOTNET:-dotnet}"; OUT="$(mktemp -d)"; trap 'rm -rf "$OUT"' EXIT
lib() {   # <folder> <assembly name> <code> [file to reference, and its assembly name]
  mkdir -p "$OUT/$1"; printf '%s\n' "$3" >"$OUT/$1/a.cs"
  local ref=""; [ -n "${4:-}" ] && ref="<Reference Include='${5:-Meitou.Stub}'><HintPath>$4</HintPath></Reference>"
  cat >"$OUT/$1/$2.csproj" <<P
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><AssemblyName>$2</AssemblyName></PropertyGroup>
<ItemGroup>$ref</ItemGroup></Project>
P
  "$DOTNET" build "$OUT/$1/$2.csproj" -c Release -o "$OUT/$1/out" >"$OUT/$1/log" 2>&1 || { grep -m3 "error" "$OUT/$1/log"; echo "FAIL: $1 did not build"; exit 1; }
}
lib full Meitou.Stub 'namespace M; public class Kept { public static int A() => 1; } public class Gone { public static int B() => 2; }'
lib less Meitou.Stub 'namespace M; public class Kept { public static int A() => 1; }'
lib moved Meitou.Other 'namespace M; public class Gone { public static int B() => 2; }'
lib passed Meitou.Stub '[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(M.Gone))] namespace M { public class Kept { public static int A() => 1; } }' "$OUT/moved/out/Meitou.Other.dll" Meitou.Other
lib mod Mod 'public class Uses { public int X() => M.Kept.A() + M.Gone.B(); }' "$OUT/full/out/Meitou.Stub.dll"
"$DOTNET" build "$HERE/RefCheck.csproj" -c Release >"$OUT/log" 2>&1 || { tail -3 "$OUT/log"; echo "FAIL: RefCheck did not build"; exit 1; }
check() { mkdir -p "$OUT/$1"; "$DOTNET" run --no-build --project "$HERE/RefCheck.csproj" -c Release -- "$OUT/mod/out/Mod.dll" "$OUT/$1" >"$OUT/$1.log" 2>&1; }
mkdir -p "$OUT/e1" "$OUT/e2" "$OUT/e3" "$OUT/e4"
cp "$OUT/full/out/Meitou.Stub.dll" "$OUT/e1/"; cp "$OUT/less/out/Meitou.Stub.dll" "$OUT/e2/"; cp "$OUT/less/out/Meitou.Stub.dll" "$OUT/moved/out/Meitou.Other.dll" "$OUT/e3/"
cp "$OUT/passed/out/Meitou.Stub.dll" "$OUT/moved/out/Meitou.Other.dll" "$OUT/e4/"
fail=0
check e1 || { echo "FAIL: refused on the engine it was built on:"; cat "$OUT/e1.log"; fail=1; }
check e4 || { echo "FAIL: a class passed on to another file was called missing:"; cat "$OUT/e4.log"; fail=1; }
for e in e2 e3; do
  if check $e || ! grep -q "MISSING class M.Gone in Meitou.Stub" "$OUT/$e.log"; then echo "FAIL: a class that is gone or moved passed ($e):"; tail -3 "$OUT/$e.log"; fail=1; fi
done
[ $fail -eq 0 ] && echo "   a class that is gone, and one that moved to another file, are both reported; one the engine passes on is fine"
exit $fail

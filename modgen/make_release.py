"""Builds the public release of The Wasteland Remembers (Meitou): ONE mod folder (all the data in LivingWasteland.mod, the code mod's
DLL, manifest and codes beside it), ready to copy into Kenshi's mods folder or to upload as one Workshop item, plus a README and a log
saver for bug reports, in one zip.

  python make_release.py GAME_DATA_DIR [--out DIR]

* data built with --release (the Play Test starts and other test-only records are left out);
* the code mod ships its DLL, manifest and codes only (its C# sources stay in the repository);
* each mod's .info gets a readable title;
* the build id (BUILD_ID) is in the zip's name and in lw_codes.json, and the log says it at start;
* the source DLL's stamp must match BUILD_ID, and a sibling folder holds the SteamCMD VDF and full change note.
"""
import argparse
import json
from pathlib import Path
import os
import re
import shutil
import subprocess
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
MODS = ["LivingWasteland"]
TITLES = {"LivingWasteland": "[Meitou] The Wasteland Remembers"}
CODE_KEEP = (".dll", ".mod", ".json", ".info", ".png")

def mod_version(build):
    """20261226dj -> "0.1.20261226+dj". Every build used to call itself 0.1.0, so Meitou's "was ... when this was saved" and a player's Watchdog
    report couldn't say which one they had."""
    m = re.fullmatch(r"(\d{8})([a-z]*)", build)
    if not m:
        raise SystemExit(f"BUILD_ID {build!r} isn't a date and letters, so the mod has no version to show.")
    return f"0.1.{m[1]}" + (f"+{m[2]}" if m[2] else "")


def stamp_version(manifest, build):
    if not manifest.exists():
        return
    data = json.loads(manifest.read_text(encoding="utf-8"))
    data["version"] = mod_version(build)
    manifest.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def meitou_versions():
    """"0.17.3 to 0.47": the range the mod loads on, from its own meitou.json (typed by hand it went stale twice)."""
    with open(os.path.join(HERE, "meitou", "LivingWastelandMeitou", "meitou.json"), encoding="utf-8") as fh:
        m = re.fullmatch(r">=(\d+\.\d+\.\d+) <(\d+)\.(\d+)\.0", json.load(fh)["gameVersion"])
    if not m:
        raise SystemExit("meitou.json: gameVersion isn't '>=a.b.c <x.y.0', so the README can't say which Meitou versions work.")
    return f"{m[1]} to {m[2]}.{int(m[3]) - 1}"


README = """THE WASTELAND REMEMBERS  (early version {build})
A Meitou mod for Kenshi. Early release: things will be rough in places, and feedback and bug reports are very welcome.

REQUIREMENTS
- MeitouClient {meitou} (0.21 or later: stolen goods, the right-click uses of keepsakes and warrants and the test features need
  it; Atlas faces and squad roles need 0.19). It does not run on plain Kenshi.

INSTALL
1. Copy the "LivingWasteland" folder in "mods" into your Kenshi mods folder
   (for Steam: C:\\Program Files (x86)\\Steam\\steamapps\\common\\Kenshi\\mods). Subscribing on the Workshop does this for you.
2. In the Meitou launcher's Mods page, tick LivingWasteland and keep it BELOW your other mods.
3. Nearly every feature can be switched off in game (U > Settings), town heat and outlaw contracts included.
4. A new game is recommended; in an existing save your squad record starts from zero.

IN GAME
- Press U for the squad record (or the button at the top right). Settings are in its Settings tab, or Esc > Settings > Mods.
- "Added talk amount" and "Rumour and gossip amount" set how much of the new talk you hear (both 25% by default).

REPORTING A BUG
1. Quit Meitou (before starting it again: the log is kept only until the next start).
2. On Windows, double-click "Save logs for a bug report.bat". On Linux or macOS, run "bash save-logs.sh" in a terminal.
   The collector prints where it saved the zip. The Linux/macOS script uses the Desktop when available and your home folder otherwise.
   It finds native Meitou installations and Kenshi's Steam Proton prefix, including registered Steam libraries.
   For a custom launcher install, pass its folder with "bash save-logs.sh /path/to/Meitou". The script uses the zip command.
   The archive contains Meitou's logs and settings, plus recent TWR playtest reports. Paths in the original files may include your user name.
3. Send that zip with a few words on what happened, and a screenshot if you have one.

KNOWN IN THIS VERSION
- The trophy neck slot has no label yet (Meitou's slot API has no label field).
- Still being tested and off by default (U > Settings, search "test"): moving outlaw camps, raids by small factions, marks on the world map,
  outpost couriers, town handovers, prices by reputation, graves, your own bar, hunters who rob you, keepsake stories and visible neck charms.
- A squad running at very high Athletics can outpace bounty crews: they walk.
- To see which build you have: press F10 and pick "Wasteland Remembers: squad record".

CREDITS
- The Shek charm and Holy Nation beads worn at the neck (setting "Visible neck charms") are 3D models by Mazal Tofuson.
"""

LOG_BAT = r"""@echo off
rem Collects the Meitou game's logs, TWR's settings, its play-test logs and saved chronicles (last 14 days) into ONE zip on your Desktop, for a bug report.
rem Run it after you quit Meitou.
setlocal
for /f %%i in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd_HHmm"') do set STAMP=%%i
set OUT=%USERPROFILE%\Desktop\WastelandRemembers_logs_%STAMP%
mkdir "%OUT%" 2>nul
powershell -NoProfile -Command "Get-ChildItem \"$env:LOCALAPPDATA\Meitou\versions\" -Directory -ErrorAction SilentlyContinue | ForEach-Object { foreach ($name in @('log', 'log_dialogue')) { $l = Join-Path $_.FullName ($name + '.txt'); if (Test-Path -LiteralPath $l -PathType Leaf) { Copy-Item -LiteralPath $l -Destination (Join-Path '%OUT%' ($name + '_' + $_.Name + '.txt')) } } }"
powershell -NoProfile -Command "$d = [Environment]::GetFolderPath('MyDocuments'); foreach ($f in @((Join-Path $d 'The Wasteland Remembers'), (Join-Path $env:LOCALAPPDATA 'The Wasteland Remembers'))) { Get-ChildItem (Join-Path $f '*') -Include 'TWR-playtest-*.txt','Squad chronicle *.html' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -gt (Get-Date).AddDays(-14) } | Copy-Item -Destination '%OUT%' }"
copy "%LOCALAPPDATA%\Meitou\mods\*.settings.txt" "%OUT%\" >nul 2>&1
copy "%LOCALAPPDATA%\Meitou\meitou.user.json" "%OUT%\" >nul 2>&1
copy "%LOCALAPPDATA%\Meitou\launcher.json" "%OUT%\" >nul 2>&1
powershell -NoProfile -Command "Compress-Archive -Path '%OUT%\*' -DestinationPath '%OUT%.zip' -Force"
rmdir /s /q "%OUT%"
echo.
echo Saved: %OUT%.zip
echo Send that one file with your bug report.
pause
"""


def read_build_stamp(dll, entry):
    """Read the compiled constant from metadata, with no Meitou DLLs or executable mod code."""
    project = Path(HERE) / "meitou" / "BuildStamp" / "BuildStamp.csproj"
    try:
        run = subprocess.run(
            [os.environ.get("DOTNET", "dotnet"), "run", "--project", str(project),
             "-c", "Release", "--", str(dll), entry],
            capture_output=True, text=True,
        )
    except OSError as error:
        raise SystemExit(f"Cannot check the build stamp in {dll.name}: {error}") from error
    stamps = [line.removeprefix("HelperBuild=") for line in run.stdout.splitlines()
              if line.startswith("HelperBuild=")]
    if run.returncode or len(stamps) != 1:
        raise SystemExit(f"Cannot check the build stamp in {dll.name}: {run.stderr.strip() or run.stdout.strip()}")
    return stamps[0]


def check_dll(dll, build, required):
    if not dll.is_file():
        if required:
            raise SystemExit(f"Missing {dll}. Build the release DLL first.")
        return
    stamp = read_build_stamp(dll, "LwMod")
    if stamp != build:
        raise SystemExit(f"{dll.name} has HelperBuild {stamp or '<missing>'}, expected {build}. Rebuild before packaging.")


def workshop_notes(changelog, build):
    """Use the section stamped for this build, including any wrapped bullets."""
    section = re.search(rf"^## Build {re.escape(build)}(?:[ \t]+[^\n]*)?\r?\n(.*?)(?=^## |\Z)",
                        changelog, re.MULTILINE | re.DOTALL)
    if section is None:
        raise SystemExit(f"Add a '## Build {build}' section to CHANGELOG.md before packaging.")
    rows = []
    for raw in section.group(1).splitlines():
        line = raw.strip()
        if not line:
            continue
        if line.startswith("- "):
            rows.append((True, line[2:]))
        elif rows and raw.startswith((" ", "\t")):
            bullet, text = rows[-1]
            rows[-1] = (bullet, text + " " + line)
        else:
            rows.append((False, line))
    if not rows:
        raise SystemExit(f"The changelog section for {build} is empty.")

    first = next((line for bullet, line in rows if bullet), rows[0][1])
    short = first.replace("**", "").replace(chr(96), "")
    full = [f"[b]Build {build}[/b]"]
    in_list = False
    for bullet, line in rows:
        if bullet != in_list:
            full.append("[list]" if bullet else "[/list]")
            in_list = bullet
        text = re.sub(r"\*\*(.+?)\*\*", r"[b]\1[/b]", line).replace(chr(96), "")
        # Markdown links in the changelog become BBCode: Steam shows [text](url) as it is (Supply Lines in dg, 2026-12-21)
        text = re.sub(r"\[([^\]]+)\]\((https?://[^)\s]+)\)", r"[url=\2]\1[/url]", text)
        full.append(("[*]" if bullet else "") + text)
    if in_list:
        full.append("[/list]")
    full.extend(["", "If something looks wrong, send the build and Meitou version with a log from "
                     "Save logs for a bug report.bat (Windows) or save-logs.sh (Linux, macOS and Proton).",
                 "", TROUBLESHOOTING])
    return short, "\n".join(full) + "\n"


# Every Steam posting carries this (CLAUDE.md): Steam can keep an old download through a resubscribe.
TROUBLESHOOTING = ("[b]Troubleshooting:[/b] if Meitou says \"Script mod not loaded: built for Meitou ...\" after an update, Steam has "
                   "kept the old download. Unsubscribe, delete [i]steamapps/workshop/content/233860/3839368189[/i], then subscribe again.")


def workshop_files(directory, item, short_note, full_note):
    directory.mkdir(parents=True, exist_ok=True)
    # TWR_STEAM_FOLDER: where the zip will be unpacked on the uploading PC (e.g. C:\TWR); without it, the folder beside the zip.
    upload_root = os.environ.get("TWR_STEAM_FOLDER", "").strip().rstrip("\\/")
    root = upload_root or directory.resolve().as_posix()
    slash = "\\" if "\\" in upload_root or ":" in upload_root else "/"
    content, preview = slash.join((root, "mods", "LivingWasteland")), slash.join((root, "preview.jpg"))
    # SteamCMD can't read a double quote in the change note, not even escaped (KeyValues Error, 2026-12-07): use single quotes
    # The whole note on one line (SteamCMD uploads keep only this; BBCode lists need no line breaks), not just the first bullet
    one_line = " ".join(part.strip() for part in full_note.splitlines() if part.strip())
    escaped = one_line.replace("\\", "\\\\").replace('"', "'")
    # no picture of ours: no line for it, and Steam keeps the one the page has
    picture = f'    "previewfile" "{preview}"\n' if os.path.exists(os.path.join(HERE, "workshop_shots", "preview.jpg")) else ""
    vdf = f'"workshopitem"\n{{\n    "appid" "233860"\n    "publishedfileid" "{item}"\n' \
          f'    "contentfolder" "{content}"\n{picture}    "changenote" "{escaped}"\n}}\n'
    (directory / "twr.vdf").write_text(vdf, encoding="utf-8")
    (directory / "change-note.bbcode.txt").write_text(full_note, encoding="utf-8")


def main(argv):
    ap = argparse.ArgumentParser()
    ap.add_argument("data")
    ap.add_argument("--out", default=os.path.join(HERE, "release"))
    ap.add_argument("--playtest", action="store_true",
                    help="a private play-test zip: keeps the Play Test Squad starts (test_only clones); never upload it to Steam")
    a = ap.parse_args(argv)
    with open(os.path.join(HERE, "BUILD_ID"), encoding="utf-8") as fh:
        build = fh.read().strip()
    root = Path(HERE)
    try:
        workshop = (root / "WORKSHOP_ID").read_text(encoding="utf-8").strip()
    except OSError as error:
        raise SystemExit(f"Cannot read WORKSHOP_ID: {error}") from error
    if not re.fullmatch(r"[1-9][0-9]*", workshop):
        raise SystemExit("WORKSHOP_ID must contain the existing Steam Workshop item number.")
    short_note, full_note = workshop_notes((root / "CHANGELOG.md").read_text(encoding="utf-8"), build)
    template = root / "meitou" / "LivingWastelandMeitou"
    check_dll(template / "LivingWastelandMeitou.dll", build, required=True)
    stage = os.path.join(a.out, "stage")
    shutil.rmtree(stage, ignore_errors=True)
    built = os.path.join(stage, "built")
    r = subprocess.run([sys.executable, os.path.join(HERE, "build_mod.py"), a.data, "--target", "meitou",
                        *([] if a.playtest else ["--release"]), "--single", "--out", built])
    if r.returncode:
        sys.exit("build failed")
    pack = os.path.join(stage, "pack")
    for m in MODS:
        src, dst = os.path.join(built, m), os.path.join(pack, "mods", m)
        check_dll(Path(src) / "LivingWastelandMeitou.dll", build, required=True)
        os.makedirs(dst)
        for f in os.listdir(src):
            if f.endswith(CODE_KEEP):
                shutil.copy2(os.path.join(src, f), dst)
        stamp_version(Path(dst) / "meitou.json", build)
        info = Path(dst) / f"_{m}.info"
        if info.exists():
            t = info.read_text(encoding="utf-8").replace(f"<title>{m}</title>", f"<title>{TITLES[m]}</title>")
            # the Workshop item this mod is uploaded to (WORKSHOP_ID), so FCS updates it instead of making a new item
            t = re.sub(r"<id>\d+</id>", f"<id>{workshop}</id>", t, count=1)
            info.write_text(t, encoding="utf-8")
    # the neck charm models (assets/neck_charms, by Mazal Tofuson): game files only, beside the helper (Meitou finds a bone mesh by bare
    # file name in the mods' folders); shown only with "Visible neck charms" on
    charms = os.path.join(HERE, "assets", "neck_charms")
    for f in sorted(os.listdir(charms)) if os.path.isdir(charms) else []:      # the public repository has no models
        if f.endswith((".mesh", ".dds", ".material", ".json")):
            shutil.copy2(os.path.join(charms, f), os.path.join(pack, "mods", MODS[0]))
    # the Workshop preview picture: FCS sends _<mod>.img from the mod's folder, SteamCMD the file twr.vdf names
    picture = os.path.join(HERE, "workshop_shots", "preview.jpg")
    if os.path.isfile(picture):                       # the public repository has no workshop pictures
        shutil.copy2(picture, os.path.join(pack, "mods", MODS[0], f"_{MODS[0]}.img"))
        shutil.copy2(picture, os.path.join(pack, "preview.jpg"))
    with open(os.path.join(pack, "README.txt"), "w", encoding="utf-8", newline="\r\n") as fh:
        fh.write(README.format(build=build, meitou=meitou_versions()))
    with open(os.path.join(pack, "Save logs for a bug report.bat"), "w", encoding="utf-8", newline="\r\n") as fh:
        fh.write(LOG_BAT)
    shutil.copy2(os.path.join(HERE, "save-logs.sh"), os.path.join(pack, "save-logs.sh"))
    # Steam uploads only mods/LivingWasteland (twr.vdf's contentfolder), so subscribers never saw the copies above (the user, 2026-12-12):
    # put both collectors in the mod's own folder too. They find the logs by %LOCALAPPDATA% / $HOME, so where they sit doesn't matter.
    shutil.copy2(os.path.join(pack, "Save logs for a bug report.bat"), os.path.join(pack, "mods", MODS[0]))
    shutil.copy2(os.path.join(HERE, "save-logs.sh"), os.path.join(pack, "mods", MODS[0]))
    with open(os.path.join(HERE, "The_Wasteland_Remembers_features.txt"), encoding="utf-8", newline="") as fh:
        features = fh.read().replace("{meitou}", meitou_versions())
    with open(os.path.join(pack, "Features.txt"), "w", encoding="utf-8", newline="") as fh:
        fh.write(features)
    api = root / "MODDER_API.md"
    if not api.is_file():
        api = root / "interop" / "MODDER_API.md"
    shutil.copy2(api, os.path.join(pack, "For modders - API.md"))
    zpath = os.path.join(a.out, f"TheWastelandRemembers_{build}{'_playtest' if a.playtest else ''}.zip")
    with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED) as z:
        for root, _, files in os.walk(pack):
            for f in files:
                p = os.path.join(root, f)
                z.write(p, os.path.relpath(p, pack))
    upload = Path(zpath).with_suffix("")
    workshop_files(upload, workshop, short_note, full_note)
    shutil.rmtree(stage)
    print(zpath)
    print(f"Extract the zip into {upload} before using {upload / 'twr.vdf'}.")
    print(f"Steam change note: {upload / 'change-note.bbcode.txt'}")


if __name__ == "__main__":
    main(sys.argv[1:])

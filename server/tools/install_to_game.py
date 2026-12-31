"""Copy this build's server into an installed Sentient Sands mod folder, keeping the player's own settings.

  python install_to_game.py "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Kenshi" [--dry-run]
  python install_to_game.py "C:\\...\\workshop\\content\\233860\\3675880187"          (the mod folder itself)
  python install_to_game.py --restore "<same path>"                                 (undo the last install)

Finds the mod folder (Kenshi\\mods\\SentientSands, or a Steam Workshop folder that holds server\\scripts\\
kenshi_llm_server.py), backs up its server\\scripts, server\\config and server\\templates, then copies this build's
files over them. NEVER touched: config\\providers.json (API keys), config\\models.json (your model list),
SentientSands_Config.ini, campaigns, logs and the embedded python. providers.json and models.json are copied only if
missing. Restart Kenshi afterwards. Plain Python 3, no extra packages.
"""
import glob
import os
import shutil
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(HERE)
KEEP = {"providers.json", "models.json"}       # never overwritten
COPY_DIRS = ("scripts", "config", "templates")


def find_target(path):
    """The mod folder (the one with server/scripts/kenshi_llm_server.py) under a Kenshi folder, or the folder itself."""
    path = os.path.abspath(path)
    marker = os.path.join("server", "scripts", "kenshi_llm_server.py")
    cands = [path, os.path.join(path, "mods", "SentientSands"), os.path.join(path, "mods", "Sentient Sands")]
    cands += glob.glob(os.path.join(path, "mods", "*"))
    steamapps = os.path.dirname(os.path.dirname(path))
    cands += glob.glob(os.path.join(steamapps, "workshop", "content", "233860", "*"))
    for c in cands:
        if os.path.isfile(os.path.join(c, marker)):
            return c
    return None


def plan(target):
    """[(source, destination)] file copies for this install."""
    out = []
    for d in COPY_DIRS:
        src_dir = os.path.join(SERVER, d)
        for root, _, files in os.walk(src_dir):
            if "__pycache__" in root:
                continue
            for f in files:
                if f.endswith(".pyc"):
                    continue
                src = os.path.join(root, f)
                rel = os.path.relpath(src, SERVER)
                dst = os.path.join(target, "server", rel)
                if d == "config" and f in KEEP and os.path.exists(dst):
                    continue
                out.append((src, dst))
    out.append((os.path.join(SERVER, "requirements.txt"), os.path.join(target, "server", "requirements.txt")))
    return [(s, d) for s, d in out if os.path.isfile(s)]


def backup(target, stamp):
    dest = os.path.join(target, f"server_backup_{stamp}")
    for d in COPY_DIRS:
        src = os.path.join(target, "server", d)
        if os.path.isdir(src):
            shutil.copytree(src, os.path.join(dest, d))
    return dest


def latest_backup(target):
    found = sorted(glob.glob(os.path.join(target, "server_backup_*")))
    return found[-1] if found else None


def merge_models(target):
    """Add model entries this build ships (such as new Ollama ones) to the player's models.json. Existing entries,
    including edited ones, are never changed. Returns the names added."""
    import json
    src = os.path.join(SERVER, "config", "models.json")
    dst = os.path.join(target, "server", "config", "models.json")
    if not (os.path.isfile(src) and os.path.isfile(dst)):
        return []
    try:
        with open(src, "r", encoding="utf-8") as f:
            ours = json.load(f)
        with open(dst, "r", encoding="utf-8") as f:
            raw = f.read()
        theirs = json.loads(raw)
        added = [k for k in ours if k not in theirs]
        if added:
            for k in added:
                theirs[k] = ours[k]
            nl = "\r\n" if "\r\n" in raw else "\n"
            with open(dst, "w", encoding="utf-8", newline="") as f:
                f.write(json.dumps(theirs, indent=2).replace("\n", nl) + (nl if raw.endswith(("\n", "\r\n")) else ""))
        return added
    except Exception as e:
        print("could not merge models.json (left as it was):", e)
        return []


def install(target, dry_run=False, stamp=None):
    stamp = stamp or time.strftime("%Y%m%d-%H%M%S")
    files = plan(target)
    if dry_run:
        return files, None
    bk = backup(target, stamp)
    for src, dst in files:
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(src, dst)
    merge_models(target)
    return files, bk


def restore(target):
    bk = latest_backup(target)
    if not bk:
        return None
    for d in COPY_DIRS:
        src = os.path.join(bk, d)
        if not os.path.isdir(src):
            continue
        for root, _, files in os.walk(src):
            for f in files:
                s = os.path.join(root, f)
                dst = os.path.join(target, "server", d, os.path.relpath(s, src))
                os.makedirs(os.path.dirname(dst), exist_ok=True)
                shutil.copy2(s, dst)
    return bk


def main(argv):
    args = [a for a in argv[1:] if not a.startswith("--")]
    if not args:
        print(__doc__)
        return 1
    target = find_target(args[0])
    if not target:
        print("Could not find an installed Sentient Sands mod under that path (looked for server/scripts/kenshi_llm_server.py).")
        return 1
    print("mod folder:", target)
    if "--restore" in argv:
        bk = restore(target)
        print("restored from", bk if bk else "nothing (no backup found)")
        return 0 if bk else 1
    files, bk = install(target, dry_run="--dry-run" in argv)
    print(f"{'would copy' if bk is None else 'copied'} {len(files)} files" + (f"; backup in {bk}" if bk else ""))
    print("Kept as they were: providers.json, models.json (new model names are added, yours are never changed), SentientSands_Config.ini, campaigns, logs, python.")
    print("Restart Kenshi to load the new server.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

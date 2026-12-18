"""Bundle a play session's logs into one small zip to share for tuning.

Run from anywhere:   python collect_logs.py --from "<Kenshi folder or the mod folder>"   (add --chats for NPC conversations)
  --from   where the game's copy of the mod lives (the folder the installer wrote to). Without it, this repo's own server folder.
  --kenshi your Kenshi folder, if --from is a Workshop folder: adds RE_Kenshi_log.txt and the plugin's log (last part only).
Writes research/session_logs/session-<timestamp>.zip at the repo root, then commit and push it (or upload the zip
in the GitHub web page: Add file > Upload files, on the branch you were told to use).

Included: server.log and its backups, debug.log, the active campaign's memory_flags.json, lore_progress.json,
seen_names.json, world_events.txt, and a README with versions. Not included: SentientSands_Config.ini and any other
config (they hold API keys), and by default the NPC chat files. Lines that look like keys or tokens are blanked.
"""
import argparse
import glob
import os
import re
import sys
import time
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(HERE)
ROOT = os.path.dirname(SERVER)
SECRET = re.compile(r"(sk-[A-Za-z0-9_\-]{10,}|(?i:bearer)\s+[A-Za-z0-9._\-]{10,}|(?i:api[_-]?key|token|secret|authorization)[\"']?\s*[:=]\s*[\"']?[A-Za-z0-9._\-]{8,})")


def scrub(text):
    return "\n".join(SECRET.sub("[REDACTED]", line) for line in text.splitlines()) + "\n"


def tail_text(path, limit):
    """The last `limit` bytes of a text file (whole file if smaller), decoded leniently."""
    size = os.path.getsize(path)
    with open(path, "rb") as fh:
        if size > limit:
            fh.seek(size - limit)
            fh.readline()
        return fh.read().decode("utf-8", errors="replace")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--from", dest="src", default=None, help="Kenshi folder or installed mod folder holding the live server")
    ap.add_argument("--kenshi", default=None, help="Kenshi folder (for RE_Kenshi_log.txt and the plugin log)")
    ap.add_argument("--chats", action="store_true", help="also include NPC conversation files from the campaign")
    ap.add_argument("--campaign", default="Default")
    args = ap.parse_args()
    base = SERVER
    mod = None
    if args.src:
        sys.path.insert(0, HERE)
        from install_to_game import find_target
        mod = find_target(args.src)
        if not mod:
            print(f"Could not find the installed mod under {args.src}. Give the Kenshi folder or the mod folder.")
            return 1
        base = os.path.join(mod, "server")
    kenshi = args.kenshi or (os.path.dirname(os.path.dirname(mod)) if mod and os.path.basename(os.path.dirname(mod)).lower() == "mods" else None)
    camp = os.path.join(base, "campaigns", args.campaign)
    files = sorted(glob.glob(os.path.join(base, "logs", "server.log*"))) + [os.path.join(base, "debug.log"), os.path.join(base, "logs", "position_samples.json")]
    if kenshi:
        for pat in ("RE_Kenshi_log.txt", "kenshi.log", "SentientSands*.log", "mods/SentientSands/*.log"):
            files += glob.glob(os.path.join(kenshi, pat))
    for n in ("memory_flags.json", "lore_progress.json", "seen_names.json", "world_events.txt"):
        files.append(os.path.join(camp, n))
    if args.chats:
        files += sorted(glob.glob(os.path.join(camp, "characters", "*")))
    files = [f for f in files if os.path.isfile(f)]
    if not files:
        print("No logs found. Run the server and play first.")
        return 1
    out_dir = os.path.join(ROOT, "research", "session_logs")
    os.makedirs(out_dir, exist_ok=True)
    out = os.path.join(out_dir, f"session-{time.strftime('%Y%m%d-%H%M%S')}.zip")
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for f in files:
            rel = os.path.relpath(f, base) if f.startswith(base) else "kenshi/" + os.path.basename(f)
            try:
                limit = 3_000_000 if os.path.basename(f).lower().startswith(("sentientsands", "re_kenshi", "kenshi")) else 20_000_000
                z.writestr(rel.replace(os.sep, "/"), scrub(tail_text(f, limit)))
            except OSError as e:
                print(f"skipped {rel}: {e}")
        z.writestr("README.txt", f"collected {time.ctime()} on {sys.platform}; python {sys.version.split()[0]}; "
                                 f"chats included: {args.chats}\nfiles: {len(files)}\n")
    print(f"wrote {out} ({os.path.getsize(out) // 1024} KB, {len(files)} files)")
    return 0


if __name__ == "__main__":
    sys.exit(main())

"""Check the repo's hand-written config against the user's real game data and report names that do not exist.

  python audit_config.py gamedata.base Newwworld.mod Dialogue.mod rebirth.mod "Reactive World.mod"

Checks: faction names resolve to a voice pool (and which fall back to the generic one), unique character names,
towns named in geography, world changes, zone encounters and services, trophy and armour item names, lore flag items.
Prints a short report; exit code 1 if any hard mismatch (a name that matches nothing).
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(HERE)
sys.path.insert(0, os.path.join(SERVER, "scripts"))
import fcs_reader  # noqa: E402
import voices  # noqa: E402

CONFIG = os.path.join(SERVER, "config")


def _load(name):
    with open(os.path.join(CONFIG, name), "r", encoding="utf-8") as f:
        return json.load(f)


def audit(paths):
    merged = fcs_reader.merge_files(paths)
    recs = list(merged.values())
    names = {r["name"].lower() for r in recs}
    types = {}
    for r in recs:
        types.setdefault(r["type"], []).append(r)

    def of_kind(pred):
        return {r["name"].lower() for r in recs if pred(r)}

    towns = of_kind(lambda r: "override town" in r["ref"] or ("faction" in r["ref"] and "residents" in r["ref"]))
    chars = of_kind(lambda r: "dialogue package" in r["ref"] or "weapons" in r["ref"] and "clothing" in r["ref"])
    hard, soft = [], []

    voices.init(CONFIG)
    facs = sorted({r["name"] for r in recs if "relations" in r["ref"] and not r["name"].startswith(("DCR", "zSpawner"))})
    generic = [f for f in facs if voices.resolve_pool("Greenlander", f) in ("wanderer", "default")]
    soft.append(("factions that fall to the generic voice", generic))

    u = _load("uniques.json")["entries"]
    miss = [e["id"] for e in u if not any(m in chars for m in e.get("match", []))]
    if miss:
        hard.append(("unique entries with no matching character name", miss))

    g = _load("geography.json")
    bad = [a for a in g["anchors"] if not any(a == t or a in t or t in a for t in towns)]
    if bad:
        soft.append(("geography anchors without a town record", bad))
    w = _load("world_changes.json")
    bad = sorted({c["town"] for c in w["changes"] if not any(c["town"] in t for t in towns)})
    if bad:
        hard.append(("world_changes towns with no town record", bad))
    z = _load("zone_encounters.json")
    bad = [t for t in z.get("towns", {}) if not any(t in x for x in towns)]
    if bad:
        hard.append(("zone_encounters towns with no town record", bad))
    sv = _load("services.json")
    bad = sorted({p["place"] for s in sv["services"] for p in s["places"] if not any(p["place"] in t for t in towns)})
    if bad:
        soft.append(("services places without a town record", bad))
    gr = _load("gear_reactions.json")
    bad = [i for tr in gr["trophies"] for i in tr["items"] if not any(i in n for n in names)]
    if bad:
        hard.append(("trophy items with no item record", bad))
    ar = _load("armour_reactions.json")
    bad = [i for s in ar["signatures"] for i in s["items"] if not any(i in n for n in names)]
    if bad:
        soft.append(("armour signature items with no item record", bad))
    lf = _load("lore_flags.json")
    bad = [i for f in lf["flags"] for i in f.get("items", []) if not any(i in n for n in names)]
    if bad:
        soft.append(("lore flag items with no item record", bad))
    return hard, soft


def main(argv):
    if len(argv) < 5:
        print(__doc__)
        return 1
    hard, soft = audit(argv[1:])
    for title, items in hard:
        print(f"MISMATCH {title}: {items}")
    for title, items in soft:
        print(f"note: {title}: {items}")
    print("audit clean" if not hard else f"{len(hard)} hard mismatch group(s)")
    return 1 if hard else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

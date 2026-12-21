"""Speakers nobody can be: content whose `factions` are all factions with no one in them.

A line's `factions` become its "my faction" check, so a line (or quest step, offer, contract) whose factions all have no members can never
be said, whatever packages it also names. Vanilla has such factions: Fisher (its only place, the Dead Fishing Village, is held by Old
Machines), and alpha leftovers such as Mercenary Police and Medics Guild. validate.py only checks that a faction's name exists, so these
went unnoticed from October to December 2026 (Sonsee's Fogmen job, 2026-12-21).

Members: squads (and characters) that name the faction, town overrides that switch a town to it, and a town's residents whose squad names
no faction of its own (they take the town's: Cat-Lon is Second Empire Exile that way).

Usage: python3 speaker_factions.py <game data dir>   (prints each dead speaker list; exit 1 if any)
"""
import glob
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
FACTION, SQUAD, CHARACTER, TOWN, TOWN_OVERRIDE = 10, 52, 1, 13, 93
RESIDENT_KEYS = ("residents", "squad default", "roaming squads", "bar squad")


def factions_with_members(db):
    """Names of the factions somebody belongs to."""
    recs = db.recs
    sids = set()
    for r in recs.values():
        if r["type"] in (SQUAD, CHARACTER):
            sids.update(e[0] for e in r["ref"].get("faction", []))
        elif r["type"] == TOWN_OVERRIDE:
            sids.update(e[0] for e in r["ref"].get("faction override", []))
        elif r["type"] == TOWN:
            own = [e[0] for e in r["ref"].get("faction", [])]
            if not own:
                continue
            for key in RESIDENT_KEYS:
                for e in r["ref"].get(key, []):
                    squad = recs.get(e[0])
                    if squad is not None and not squad["ref"].get("faction"):
                        sids.update(own)
    return {recs[s]["name"] for s in sids if s in recs and recs[s]["type"] == FACTION}


def all_factions(db):
    return {r["name"] for r in db.recs.values() if r["type"] == FACTION}


def dead_speakers(db, content_dir=os.path.join(HERE, "content")):
    """(file, id, factions) for every `factions` list naming only game factions nobody belongs to.
    Names that aren't game factions (TWR's own, labels) are left to the other checks."""
    known, alive = all_factions(db), factions_with_members(db)
    found = []

    def walk(o, f, ctx):
        if isinstance(o, dict):
            ctx = o.get("id") or ctx
            fl = o.get("factions")
            if isinstance(fl, list) and fl and all(isinstance(x, str) and x in known and x not in alive for x in fl):
                found.append((f, ctx, fl))
            for v in o.values():
                walk(v, f, ctx)
        elif isinstance(o, list):
            for v in o:
                walk(v, f, ctx)

    for path in sorted(glob.glob(os.path.join(content_dir, "*.json"))):
        with open(path, encoding="utf-8") as fh:
            walk(json.load(fh), os.path.basename(path), "")
    return found


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    import gamedb
    found = dead_speakers(gamedb.GameDB(argv[1]))
    for f, ctx, fl in found:
        print(f"{f}: {ctx or '(top level)'}: nobody belongs to {', '.join(fl)}")
    print(f"{len(found)} speaker lists with no one to say them")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

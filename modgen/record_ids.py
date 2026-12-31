"""Stable record ids across builds.

The builder numbers records in build order, so any content change used to shift the id of everything compiled after it. Saves keep
items, characters, squads and the rest by id: after an update a saved TWR item pointed at whatever record had taken its old number
(seen in play 2026-12-05: the Old Empire Katana and a Bounty Hunter's Warrant turned into dialogue lines).

So, after a build, every record of ours gets its final id here:
- a named record (anything but the numbered DIALOGUE_LINE / DIALOG_ACTION sub-records) keeps the number `record_ids.json` holds for its
  type, name and occurrence; a new one gets the next free number, which is written back to the registry (commit it);
- a numbered sub-record gets a number from ANON_BASE up, in build order. Saves don't keep those, and their range never meets a named one.

The registry was seeded from build 20261203cd3, the build on Steam, so players' items come back to the right records.
"""
import json
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
REGISTRY = os.path.join(HERE, "record_ids.json")
ANON_BASE = 1_000_000
RESERVED = range(950_000, 952_000)    # hand-pinned ids in content.py (Grey Ribbon clones, successor tokens): never allocated here
ANON_NAME = re.compile(r"^(DIALOGUE_LINE|DIALOG_ACTION)(\d+)$")


def _number(sid, file):
    return int(sid[: -len(file) - 1]) if sid.endswith("-" + file) and sid[: -len(file) - 1].isdigit() else None


def is_anonymous(rec, file):
    """A numbered sub-record: its name is a fixed prefix and its own number."""
    m = ANON_NAME.match(rec.get("name") or "")
    return bool(m) and int(m.group(2)) == _number(rec["sid"], file)


def keys(records, file):
    """(sid, key) for each named record of `file`, the key being type|name|occurrence, in record order."""
    seen, out = {}, []
    for r in records:
        if _number(r["sid"], file) is None or is_anonymous(r, file):
            continue
        base = f"{r['type']}|{r['name']}"
        n = seen.get(base, 0)
        seen[base] = n + 1
        out.append((r["sid"], f"{base}|{n}"))
    return out


def load(path=REGISTRY):
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


def save(registry, path=REGISTRY):
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(registry, fh, indent=0, sort_keys=True, ensure_ascii=False)
        fh.write("\n")


def plan(records, file, registry):
    """The old sid -> new sid map for `file`'s records, and whether the registry gained entries."""
    table = registry.setdefault(file, {"next": 1, "ids": {}})
    ids = table["ids"]
    used = set(ids.values())
    mapping, grew = {}, False
    for sid, key in keys(records, file):
        if key not in ids:
            while table["next"] in used or table["next"] in RESERVED:
                table["next"] += 1
            ids[key] = table["next"]
            used.add(table["next"])
            grew = True
        mapping[sid] = f"{ids[key]}-{file}"
    anon = ANON_BASE
    for r in records:
        if _number(r["sid"], file) is not None and is_anonymous(r, file):
            mapping[r["sid"]] = f"{anon}-{file}"
            anon += 1
    return mapping, grew


def apply(value, mapping):
    """`value` with every sid string in `mapping` replaced, and numbered names renumbered to match (deep, returns a new value)."""
    if isinstance(value, str):
        return mapping.get(value, value)
    if isinstance(value, list):
        return [apply(v, mapping) for v in value]
    if isinstance(value, tuple):
        return tuple(apply(v, mapping) for v in value)
    if isinstance(value, dict):
        out = {apply(k, mapping) if isinstance(k, str) else k: apply(v, mapping) for k, v in value.items()}
        if "sid" in value and isinstance(value.get("name"), str) and value["sid"] in mapping:
            m = ANON_NAME.match(value["name"])
            if m and m.group(2) == value["sid"].split("-", 1)[0]:
                out["name"] = m.group(1) + out["sid"].split("-", 1)[0]
        return out
    return value


def seed(mod_path, file, registry):
    """Registry entries for every named record in a built .mod (the build players have)."""
    import sys
    sys.path.insert(0, os.path.join(os.path.dirname(HERE), "server", "tools"))
    import fcs_reader
    recs = list(fcs_reader.merge_files([mod_path]).values())
    recs = [r for r in recs if _number(r["sid"], file) is not None]
    recs.sort(key=lambda r: _number(r["sid"], file))
    table = registry.setdefault(file, {"next": 1, "ids": {}})
    for sid, key in keys(recs, file):
        table["ids"].setdefault(key, _number(sid, file))
    table["next"] = max([table["next"]] + [_number(r["sid"], file) + 1 for r in recs if _number(r["sid"], file) < RESERVED.start])
    return registry


if __name__ == "__main__":
    import sys
    if len(sys.argv) != 3:
        print("usage: record_ids.py <built .mod to seed from> <mod file name, e.g. LivingWasteland.mod>")
        sys.exit(2)
    reg = seed(sys.argv[1], sys.argv[2], load())
    save(reg)
    print(f"{len(reg[sys.argv[2]]['ids'])} named records pinned, next {reg[sys.argv[2]]['next']}")

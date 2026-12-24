"""The spoken-line catalogue: every text TWR's dialogue says, for translators, and checks of the translations.

    python modgen/line_catalogue.py export <LivingWasteland.mod>      writes modgen/locale/lines_source.json
    python modgen/line_catalogue.py check                               checks every lines_<code>.json beside the DLL

`lines_source.json` lists each distinct DIALOGUE_LINE text of the built mod once, in dialogue order, with the name of the dialogue it
first appears in (context for the translator), then the names and descriptions of the mod's own items, gear, starts, factions and map
papers (context "record <type>: <name>"), which RecordLanguage.cs shows translated. A translation is `modgen/meitou/LivingWastelandMeitou/lines_<code>.json`, an object from
the exact English text to its translation, read by LineLanguage.cs in game. Re-export after a build that changes lines: `check` then
lists the lines each language is missing.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "server", "tools"))
import fcs_reader  # noqa: E402

SOURCE = os.path.join(HERE, "locale", "lines_source.json")
DLL_DIR = os.path.join(HERE, "meitou", "LivingWastelandMeitou")
LANGUAGES = ("de_DE", "es_ES", "fr_FR", "it_IT", "ja_JP", "ko_KR", "pt_BR", "ru_RU", "zh_CN")
TOKEN = re.compile(r"/[A-Z][A-Z0-9_]*/")
HOLE = re.compile(r"\{\d+[^}]*\}")
T_DIALOGUE, T_LINE = 18, 19
OWN = "-LivingWasteland.mod"
# Record types whose texts a player reads, and which of them: BUILDING (the grave pieces' build menu text), WEAPON, ARMOUR, ITEM,
# FACTION, TOWN, MAP_ITEM, NEW_GAME_STARTOFF.
SHOWN = {0: ("Description",), 2: ("name", "description"), 3: ("name", "description"), 4: ("name", "description"),
         10: ("name",), 13: ("name",), 49: ("name",), 64: ("name", "description")}


def texts(rec):
    """A line record's texts in variant order."""
    keys = sorted((k for k in rec["str"] if k.startswith("text")), key=lambda k: int(k[4:] or 0))
    return [rec["str"][k] for k in keys if rec["str"][k].strip()]


def export(mod_path):
    """[{"text", "context"}] for every distinct line text, walking each dialogue's tree in order."""
    records = fcs_reader.parse(mod_path)["records"]
    by_sid = {r["sid"]: r for r in records}
    seen, out = set(), []

    def visit(sid, context, path):
        rec = by_sid.get(sid)
        if rec is None or rec["type"] != T_LINE or sid in path:
            return
        for t in texts(rec):
            if t not in seen:
                seen.add(t)
                out.append({"text": t, "context": context})
        for child, *_ in rec["ref"].get("lines", []):
            visit(child, context, path | {sid})

    for rec in records:
        if rec["type"] == T_DIALOGUE:
            for first, *_ in rec["ref"].get("lines", []):
                visit(first, rec["name"], frozenset())
    for rec in records:          # lines no dialogue reaches (none expected)
        if rec["type"] == T_LINE:
            visit(rec["sid"], "", frozenset())
    for rec in records:
        if rec["type"] not in SHOWN or not rec["sid"].endswith(OWN):
            continue
        for field in SHOWN[rec["type"]]:
            t = rec["name"] if field == "name" else rec["str"].get(field, "")
            if t.strip() and t not in seen:
                seen.add(t)
                out.append({"text": t, "context": f"record {rec['type']}: {rec['name']}"})
    return out


def problems(english, translated):
    """What is wrong with one translation: tokens or {holes} that differ from the English, or a blank."""
    found = []
    if not translated.strip():
        found.append("blank")
    if sorted(TOKEN.findall(english)) != sorted(TOKEN.findall(translated)):
        found.append("tokens differ")
    if sorted(HOLE.findall(english)) != sorted(HOLE.findall(translated)):
        found.append("holes differ")
    return found


def check():
    source = [e["text"] for e in json.load(open(SOURCE, encoding="utf-8"))]
    bad = 0
    for code in LANGUAGES:
        path = os.path.join(DLL_DIR, f"lines_{code}.json")
        if not os.path.exists(path):
            print(f"{code}: no file")
            continue
        table = json.load(open(path, encoding="utf-8"))
        missing = [t for t in source if t not in table]
        wrong = [(t, p) for t, v in table.items() for p in problems(t, v)]
        print(f"{code}: {len(source) - len(missing)} of {len(source)} lines, {len(wrong)} problems")
        for t, p in wrong[:20]:
            print(f"  {p}: {t[:80]}")
        bad += len(wrong)
    return bad


def main(argv):
    if len(argv) >= 2 and argv[0] == "export":
        entries = export(argv[1])
        os.makedirs(os.path.dirname(SOURCE), exist_ok=True)
        with open(SOURCE, "w", encoding="utf-8", newline="\n") as fh:
            json.dump(entries, fh, ensure_ascii=False, indent=0)
            fh.write("\n")
        print(f"{len(entries)} lines -> {SOURCE}")
        return 0
    if argv[:1] == ["check"]:
        return 1 if check() else 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

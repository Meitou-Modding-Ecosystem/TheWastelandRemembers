"""The spoken-line catalogue: every text TWR's dialogue says, for translators, and checks of the translations.

    python modgen/line_catalogue.py export <LivingWasteland.mod>      writes modgen/locale/lines_source.json
    python modgen/line_catalogue.py code                                refreshes the texts the C# builds (code_texts.py)
    python modgen/line_catalogue.py packs <lw_codes.json>               refreshes the pack texts the C# shows (Atlas, jobs, titles, own bar)
    python modgen/line_catalogue.py check                               checks every lines_<code>.json beside the DLL

`lines_source.json` lists each distinct DIALOGUE_LINE text of the built mod once, in dialogue order, with the name of the dialogue it
first appears in (context for the translator), then the names and descriptions of the mod's own items, gear, starts, factions and map
papers (context "record <type>: <name>"), which RecordLanguage.cs shows translated, then the texts the C# builds (context "code <file>:<line>",
templates with {0} holes that LineLanguage.Shown matches at display time; `code` refreshes them alone, without the .mod), then the pack texts
the C# reads from lw_codes.json and shows (context "pack <section>: <field>", named holes such as {outpost} numbered like the C# ones; export
finds lw_codes.json beside the .mod). A translation is `modgen/meitou/LivingWastelandMeitou/lines_<code>.json`, an object from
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
import code_texts  # noqa: E402

SOURCE = os.path.join(HERE, "locale", "lines_source.json")
DLL_DIR = os.path.join(HERE, "meitou", "LivingWastelandMeitou")
LANGUAGES = ("de_DE", "es_ES", "fr_FR", "it_IT", "ja_JP", "ko_KR", "pt_BR", "ru_RU", "uk_UA", "zh_CN")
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


def code(entries):
    """entries with the C# texts replaced by a fresh harvest; texts the interface catalogue or the .mod already has are left out."""
    kept = [e for e in entries if not e["context"].startswith("code ")]
    seen = {e["text"] for e in kept}
    ui_path = os.path.join(DLL_DIR, "ui_locales.json")
    interface = set(json.load(open(ui_path, encoding="utf-8")).get("de_DE", {})) if os.path.exists(ui_path) else set()
    for text, context in code_texts.harvest(DLL_DIR).items():
        if text not in seen and text not in interface:
            seen.add(text)
            kept.append({"text": text, "context": context})
    return kept


# lw_codes.json sections the C# shows to the player, and the fields of each that hold player text (dict keys count as the field "key").
# Character names (camps, outlaws, named kills) and ids (variables, rumours, deeds, said roots) stay English and are left out.
PACK_FIELDS = {
    "atlas": {"region", "known", "explored", "about", "epithet", "wantedFor", "vague", "place", "lines"},
    "jobDetails": {"title", "steps", "item", "payers", "rewardItems", "issuerName"},
    "notoriety": {"name"},
    "temperaments": {"admires", "despises", "fears"},
    "ownBar": {"say", "reply", "lines", "line", "page"},
    "variableMoments": {"caption", "place"},
    "nearPlaces": {"town"},
    "farPlaces": {"town"},
}
# Atlas tables keyed by the name the Atlas shows as a heading: places, people, factions (whose value is its "about" text).
PACK_NAMED = ("places", "people", "factions")


def pack_texts(codes):
    """{text: context} for the player texts in a parsed lw_codes.json, named {holes} numbered in order of appearance."""
    found = {}

    def add(text, context):
        text = code_texts.numbered(text.strip())
        if re.search(r"[A-Za-z]{2}", text) and not text.endswith((".mod", ".base")) and not re.fullmatch(r"[a-z]+", text):
            found.setdefault(text, context)       # a bare lower-case word is a title id (temperaments), not shown

    def visit(value, section, field):
        fields = PACK_FIELDS[section]
        if isinstance(value, dict):
            for key, inner in value.items():
                visit(inner, section, key if key in fields else field)
        elif isinstance(value, list):
            for inner in value:
                visit(inner, section, field)
        elif isinstance(value, str) and field in fields:
            add(value, f"pack {section}: {field}")

    atlas = codes.get("atlas", {})
    for table in PACK_NAMED:
        for name, inner in atlas.get(table, {}).items():
            add(name, f"pack atlas: {table[:-1] if table != 'people' else 'person'} name")
            visit(inner, "atlas", "about")
    for section in PACK_FIELDS:
        visit({k: v for k, v in codes.get(section, {}).items() if k not in PACK_NAMED} if section == "atlas" else codes.get(section, {}),
              section, None)
    return found


def packs(entries, codes_path):
    """entries with the pack texts replaced by those of codes_path; texts already listed are left out."""
    if codes_path is None:
        return entries
    kept = [e for e in entries if not e["context"].startswith("pack ")]
    seen = {e["text"] for e in kept}
    for text, context in pack_texts(json.load(open(codes_path, encoding="utf-8-sig"))).items():
        if text not in seen:
            seen.add(text)
            kept.append({"text": text, "context": context})
    return kept


def codes_beside(mod_path):
    """The lw_codes.json of the build the .mod came from: beside it or in a folder under it."""
    folder = os.path.dirname(os.path.abspath(mod_path))
    for root, _, files in os.walk(folder):
        if "lw_codes.json" in files:
            return os.path.join(root, "lw_codes.json")
    return None


def write(entries):
    os.makedirs(os.path.dirname(SOURCE), exist_ok=True)
    with open(SOURCE, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(entries, fh, ensure_ascii=False, indent=0)
        fh.write("\n")
    print(f"{len(entries)} lines -> {SOURCE}")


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
        write(packs(code(export(argv[1])), codes_beside(argv[1])))
        return 0
    if len(argv) >= 2 and argv[0] == "packs":
        write(packs(json.load(open(SOURCE, encoding="utf-8")), argv[1]))
        return 0
    if argv[:1] == ["code"]:
        write(code(json.load(open(SOURCE, encoding="utf-8"))))
        return 0
    if argv[:1] == ["check"]:
        return 1 if check() else 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

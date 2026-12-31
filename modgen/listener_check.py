#!/usr/bin/env python3
"""Listener check: lines that don't fit who hears them (IMMERSION_AUDIT.md, step 1).

For every line in content/*.json it works out who can hear it from the dialogue's and the line's guards (target race, the
speaker's race when the player is the one talking, DC_IS_FEMALE, DC_SQUAD_SIZE), then runs each rule against every listener
that can still be there: male and female Greenlander, Scorchlander and Shek, Hiver, Skeleton, a squad of one and of several.
A row means some listener can hear a word that is wrong for them. Vanilla's word swaps (/FLATSKIN/, /BROTHER/, /BOY/, /HE/,
/IWE/...) are how vanilla fits a line to its listener, so they are never flagged.

Reviewed exceptions live in listener_allow.json: {"rule": ..., "id": ..., "text": ..., "why": ...}. An entry matches on rule,
dialogue id and the exact text, so a changed line is checked again.

    python3 listener_check.py            # rows not yet reviewed; exit 1 if any
    python3 listener_check.py --all      # every row, reviewed ones marked
"""
import glob
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
CONTENT = os.path.join(HERE, "content")
ALLOW = os.path.join(HERE, "listener_allow.json")

# Generated files are fixed in their generator, not by hand.
GENERATED = {"x_atlas.json": "gen_atlas.py", "x_far_news.json": "gen_far_news.py",
             "x_outlaw_gossip.json": "gen_outlaw_gossip.py", "x_raids.json": "gen_raids.py",
             "x_title_temperaments.json": "gen_title_temperaments.py",
             "x_title_temperaments_cannibals.json": "gen_title_temperaments.py"}

HUMAN, SHEK, HIVE, SKELETON, OTHER = "human", "Shek", "Hiver", "Skeleton", "other"


def race_group(name):
    n = name.strip()
    if n in ("Greenlander", "Scorchlander"):
        return HUMAN
    if n == "Shek":
        return SHEK
    if "Hive" in n:
        return HIVE
    if n.startswith("Skeleton") or n in ("P4 Unit", "Soldierbot"):
        return SKELETON
    return OTHER


# Hivers and skeletons have no sex in the character editor ("-"). Other races call Hivers "he" (kenshi.wiki/hive) and
# vanilla's /BROTHER/ and /BOY/ give the man's word to anyone not female, so "-" takes male address and never female.
ARCHETYPES = [(HUMAN, "m"), (HUMAN, "f"), (SHEK, "m"), (SHEK, "f"), (HIVE, "-"), (SKELETON, "-")]
PLAYER_SPEAKERS = {"T_TARGET_IF_PLAYER", "T_TARGET"}

SWAP = re.compile(r"/[A-Z_0-9]+/")


def words(text):
    return SWAP.sub(" ", text)


# ---- rules: each takes the line's text (swaps removed) and one listener, returns a reason or None -------------------
# One flatskin: the listener, or someone pointed at. Not "flatskin lands", "a flatskin lord": talk about humans in general.
ATTRIBUTIVE = ("lords?|lady|ladies|lands?|cells?|names?|matters?|ruins|graves|priests?|farms?|forts?|nations?|towns?|"
               "cit(?:y|ies)|thieves|luxury|kingdoms?|gods?|laws?|coin|money|ways|wars?|armies|army|guards?|soldiers")
FLATSKIN = re.compile(r"\bflat-?skin(?!s)\b(?!\s+(?:%s)\b)" % ATTRIBUTIVE, re.I)
YOU_FLATSKINS = re.compile(r"\byou(?:r)?\s+(?:\w+\s+)?flat-?skins\b", re.I)
HUMAN_YOU = re.compile(r"\byou(?:r)?\s+(?:\w+\s+)?humans?\b|\bhumans? like you\b|\bdoes a human\b"
                       r"|,\s*human[.!?,]|^human[,!]", re.I)
MALE_ADDR = re.compile(r"(?:,\s*|^|\b(?:you|young|good|old)\s+)(?:lad|laddie|sir|son|sonny|boy|brother|mister|"
                       r"gentleman|fella|fellow|chap|my lord|man)(?=\s*[.!?,;]|\s*$)|\byoung man\b|^(?:a|another) (?:\w+ )?man[.!?]|\byou(?:'re| are)"
                       r" (?:a |one )?(?:\w+ )?(?:man|lad|boy|gentleman|fellow)\b"
                       r"|\byou\b[^.?!]{0,30}\b(?:like|of) an? man\b", re.I)
FEMALE_ADDR = re.compile(r"(?:,\s*|^|\b(?:you|young|good|old)\s+)(?:lass|lassie|madam|ma'am|missy|miss|girl|sister|"
                         r"my lady|lady|woman|love|dear)(?=\s*[.!?,;]|\s*$)|\byoung lady\b|\byou(?:'re| are)"
                         r" (?:a |one )?(?:\w+ )?(?:woman|lass|girl|lady)\b", re.I)
SQUAD_MEN = re.compile(r"\byour (?:men|lads|boys|girls|lasses|brothers|sisters)\b", re.I)
SQUAD_SIZE = re.compile(r"\b(?:you two|you three|both of you|the two of you|the pair of you|you alone|all alone|"
                        r"on your own(?=[.!?,])|by yourself|all of you|you lot|your friends|your companions|your mates)\b", re.I)


def r_flatskin(text, who):
    if who["race"] == HUMAN:
        return None
    if FLATSKIN.search(text) or YOU_FLATSKINS.search(text):
        return f"literal 'flatskin' heard by a {who['race']} (use /FLATSKIN/ or reword)"
    return None


def r_human(text, who):
    if who["race"] in (HUMAN, OTHER):
        return None
    if HUMAN_YOU.search(text):
        return f"'human' aimed at a {who['race']}"
    return None


def r_gender(text, who):
    if who["sex"] == "f" and MALE_ADDR.search(text):
        return f"male address ({MALE_ADDR.search(text).group(0).strip(' ,')}) heard by a " + \
            ("woman" if who["sex"] == "f" else who["race"])
    if who["sex"] != "f" and FEMALE_ADDR.search(text):
        return f"female address ({FEMALE_ADDR.search(text).group(0).strip(' ,')}) heard by a " + \
            ("man" if who["sex"] == "m" else who["race"])
    if SQUAD_MEN.search(text):
        return f"'{SQUAD_MEN.search(text).group(0)}' assumes the squad's sex"
    return None


def r_size(text, who):
    m = SQUAD_SIZE.search(text)
    if m and who["size"] != "any":
        return None
    return f"'{m.group(0)}' assumes the squad's size" if m else None


# Skeletons don't feel hunger, ignore weather and leak oil, not blood (kenshi.wiki/skeleton); they have no skin, hair or flesh.
SKELETON_BODY = re.compile(r"\byou(?:'re| are| look| must be| seem)? (?:so |very |too |half |bloody )?(?:hungry|starving|famished|cold|freezing|frozen|"
                           r"sunburnt|sunburned)\b|\beat something(?! else)\b|\bget something to eat\b|\byour (?:blood|skin|hair|flesh|belly|stomach)\b"
                           r"|\byou(?:'ll)? (?:starve|freeze)\b", re.I)


def r_skeleton(text, who):
    if who["race"] != SKELETON:
        return None
    m = SKELETON_BODY.search(text)
    return f"'{m.group(0)}' said to a skeleton" if m else None


RULES = {"A-flatskin": r_flatskin, "A-human": r_human, "A-gender": r_gender, "B-skeleton": r_skeleton, "F-size": r_size}


# ---- who can hear a line -------------------------------------------------------------------------------------------
def conds(spec, who):
    """DC_IS_FEMALE and DC_SQUAD_SIZE conditions on `who` ("me" or "target") in a dialogue or line spec."""
    out = []
    for c in spec.get("if", []) or []:
        if str(c.get("who", "me")) in (who, {"me": "0", "target": "1"}[who]):
            out.append(c)
    return out


def narrow(listeners, races, cond_list):
    keep = listeners
    if races:
        groups = {race_group(r) for r in races}
        keep = [w for w in keep if w["race"] in groups]
    for c in cond_list:
        name, cmp_, value = c.get("cond"), c.get("cmp", "=="), c.get("value", 1)
        value = 1 if value is True else (0 if value is False else value)
        if name == "DC_IS_FEMALE" and cmp_ in ("==", "="):
            keep = [w for w in keep if (w["sex"] == "f") == bool(value)]
        elif name in ("DC_STARVING", "DC_HUNGRY") and value:
            keep = [w for w in keep if w["race"] != SKELETON]          # skeletons never hunger (kenshi.wiki/skeleton)
        elif name == "DC_SQUAD_SIZE":
            keep = [dict(w, size="pinned") for w in keep]
    return keep


def listeners_for(dlg, chain):
    """Everyone who can hear the last line in `chain` (the lines from the dialogue down to it)."""
    line = chain[-1]
    speaker = line.get("speaker", "T_ME")
    base = [{"race": r, "sex": s, "size": "any"} for r, s in ARCHETYPES]
    if speaker in PLAYER_SPEAKERS:
        # The player speaks; the dialogue's own speaker ("me") hears it.
        races = list(dlg.get("races", []) or [])
        cl = conds(dlg, "me")
        for ln in chain:
            if ln.get("speaker", "T_ME") == speaker or ln is line:
                races += ln.get("races", []) or []
                cl += conds(ln, "me")
        if dlg.get("characters") or any(ln.get("characters") for ln in chain):
            return []          # a named character: their race and sex are known; reviewed by hand
        heard = narrow(base, races, cl)
        return [dict(w, size="one") for w in heard]
    races = list(dlg.get("target_races", []) or [])
    cl = conds(dlg, "target")
    for ln in chain:
        races += ln.get("target_races", []) or []
        cl += conds(ln, "target")
    return narrow(base, races, cl)


def texts(line):
    say = line.get("say")
    if isinstance(say, str):
        return [say]
    return [s for s in (say or []) if isinstance(s, str)]


def walk_lines(lines, chain):
    for ln in lines or []:
        if not isinstance(ln, dict):
            continue
        yield ln, chain + [ln]
        yield from walk_lines(ln.get("then"), chain + [ln])


def dialogues(obj):
    """Every dialogue-shaped dict (one with 'lines') anywhere in a pack."""
    if isinstance(obj, dict):
        if isinstance(obj.get("lines"), list) and ("event" in obj or "id" in obj):
            yield obj
            return
        for v in obj.values():
            yield from dialogues(v)
    elif isinstance(obj, list):
        for v in obj:
            yield from dialogues(v)


def job_dialogues(pack):
    """What job givers say (quest offers, steps and reports, contracts), shaped like dialogues: they were never checked (SWEEP.md), and called
    a Shek a flatskin and a woman brother. "say", a contract's "offer" and the like are the giver's; "accept" and "decline" are the player's."""
    GIVER, PLAYER = ("say", "offer", "accepted", "report", "handin", "say_alive"), ("accept", "decline")

    def lines(part):
        for key in GIVER + PLAYER:
            said = part.get(key)
            said = [said] if isinstance(said, str) else said
            if isinstance(said, list) and all(isinstance(t, str) for t in said):
                yield dict({"say": said}, **({"speaker": "T_TARGET_IF_PLAYER"} if key in PLAYER else {}))

    for kind in ("quests", "contracts"):
        for job in (pack.get(kind) or []) if isinstance(pack, dict) else []:
            for part in [job, job.get("offer"), job.get("report"), *(job.get("steps") or [])]:
                if isinstance(part, dict) and (found := list(lines(part))):
                    yield dict({k: v for k, v in part.items() if k in ("races", "target_races", "if", "characters")}, id=job["id"], lines=found)


def check_pack(name, pack):
    rows = []
    for dlg in [*dialogues(pack), *job_dialogues(pack)]:
        did = dlg.get("id") or dlg.get("name") or "?"
        for line, chain in walk_lines(dlg.get("lines"), []):
            if line.get("silent"):
                continue
            heard = listeners_for(dlg, chain)
            for text in texts(line):
                plain = words(text)
                for rule, fn in RULES.items():
                    seen = set()
                    for who in heard:
                        why = fn(plain, who)
                        if why and why not in seen:
                            seen.add(why)
                            rows.append({"file": name, "id": did, "rule": rule, "text": text, "why": why,
                                         "speaker": line.get("speaker", "T_ME")})
                            break
    return rows


def load_allow(path=ALLOW):
    if not os.path.exists(path):
        return []
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


def allowed(row, allow):
    return any(a.get("rule") == row["rule"] and a.get("id") == row["id"] and a.get("text") == row["text"] for a in allow)


def run(content=CONTENT, allow_path=ALLOW):
    rows = []
    for path in sorted(glob.glob(os.path.join(content, "*.json"))):
        name = os.path.basename(path)
        if name.startswith("_"):
            continue                                          # samples and generator inputs: not built (build_mod.py)
        with open(path, encoding="utf-8") as fh:
            rows += check_pack(name, json.load(fh))
    allow = load_allow(allow_path)
    for r in rows:
        r["reviewed"] = allowed(r, allow)
    stale = [a for a in allow if not any(a.get("rule") == r["rule"] and a.get("id") == r["id"]
                                         and a.get("text") == r["text"] for r in rows)]
    return rows, stale


def main(argv):
    rows, stale = run()
    show_all = "--all" in argv
    open_rows = [r for r in rows if not r["reviewed"]]
    for r in rows if show_all else open_rows:
        mark = "ok " if r["reviewed"] else "-- "
        src = f" (fix in {GENERATED[r['file']]})" if r["file"] in GENERATED else ""
        print(f"{mark}{r['rule']:11} {r['file']}{src} {r['id']}: {r['text'][:110]!r}  [{r['why']}]")
    for a in stale:
        print(f"stale allowlist entry (line changed or gone): {a.get('id')} {a.get('text', '')[:60]!r}")
    print(f"listener check: {len(rows)} rows, {len(open_rows)} not reviewed, {len(stale)} stale allowlist entries")
    return 1 if open_rows or stale else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

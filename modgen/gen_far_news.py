"""Write content/x_far_news.json: garbled news of a boss's death or capture, for speakers too far away to have the real story.

Talk about a boss stays near the boss's home (content.py boss_anchor: within 1.6 times the "Outlaw news range", 8 km by default).
Out to twice that (the far ring, LwMod.TownRing), people have heard something, but not much: who it was, roughly where, and not
whether it was a death or a capture. This writes two bar-talk dialogues per Atlas person with a home (killed, taken), each limited to
that home's far ring by {"far_place": town}. The states are read from the person's own "still alive" rumour dialogue.

  python3 gen_far_news.py            # writes content/x_far_news.json
  python3 gen_far_news.py --check    # fails if the file is out of date
"""
import glob
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "content", "x_far_news.json")
NATION_HEADS = ("Holy Lord Phoenix", "Emperor Tengu", "Esata the Stone Golem")   # talked about everywhere: no far ring
HELD = ("High Inquisitor Valtena", "Blue Eyes")   # homes corrected 2026-12-22, which would add new talk: held for a play-tested build (SWEEP.md)
SPEAKERS = ["Drifters", "Free Traders", "Nomads", "Vagrants", "Mercenary Guild", "Traders Guild", "Bounty Hunters", "Tech Hunters",
            "Empire Peasants", "United Cities", "The Holy Nation", "Shek Kingdom", "Anti-Slavers", "Slave Traders",
            "Swampers", "Hounds", "Shinobi Thieves"]
DEAD = ["Word {from_region} is that {who} is dead. Or gone. It changes every time it's told.",
        "Somebody big died {in_region}. {Who}, I think. Could be wrong.",
        "A trader swore {who} was killed. Said an army did it. Probably a handful of drifters with luck.",
        "I heard {who} is dead. Couldn't tell you who did it. Everyone I ask names someone different."]
TAKEN = ["I heard {who} was taken. Or killed. Somewhere {in_region}, anyway.",
         "Story going round that {who} is in someone's chains. Nobody agrees whose.",
         "Someone caught {who}, or so a caravan guard told me. Caravan guards lie.",
         "Is {who} dead or just caught? Depends which bar you drink in."]


def who(epithet):
    e = epithet.strip()
    if re.match(r"(the|a|an) ", e, re.I) or re.match(r"\w+'s ", e):
        return e
    return "the " + e


def anchor(person, places):
    """The town a person's talk is tied to: as content.py's boss_anchor."""
    town = person.get("place")
    if town:
        return town
    r = (person.get("region") or "").lower()
    return next((n for n, pl in places.items() if r and pl.get("region") and pl["region"].lower() in r), None)


def dialogues():
    d = {}
    for f in sorted(glob.glob(os.path.join(HERE, "content", "*.json"))):
        if os.path.basename(f) == os.path.basename(OUT):
            continue
        try:
            with open(f, encoding="utf-8") as fh:
                pack = json.load(fh)
        except (OSError, ValueError):
            continue
        for x in (pack.get("dialogues") or []) if isinstance(pack, dict) else []:
            if isinstance(x, dict) and "id" in x:
                d[x["id"]] = x
    return d


def fates(prefixes, d):
    """(killed state, taken state) from the person's "still alive" dialogue: both states held false."""
    for i in sorted(d):
        if any(i.startswith(p) for p in prefixes):
            st = d[i].get("states") or []
            if len(st) == 2 and all(v is False for _, v in st):
                names = [s for s, _ in st]
                killed = next((s for s in names if "killed" in s), None)
                taken = next((s for s in names if s != killed), None)
                if killed and taken:
                    return killed, taken
    # No "still alive" line: a "taken" line holds one state true and the killed state false.
    for i in sorted(d):
        if any(i.startswith(p) for p in prefixes):
            st = d[i].get("states") or []
            if len(st) == 2 and st[0][1] is True and st[1][1] is False and "killed" in st[1][0]:
                return st[1][0], st[0][0]
    return None


def build():
    with open(os.path.join(HERE, "content", "_atlas.json"), encoding="utf-8") as fh:
        atlas = json.load(fh)
    places, d, out = atlas.get("places", {}), dialogues(), []
    for name, p in atlas.get("people", {}).items():
        if name in NATION_HEADS + HELD or not p.get("rumours"):
            continue
        town, f = anchor(p, places), fates(p["rumours"], d)
        if not town or not f:
            continue
        region = (places.get(town) or {}).get("region") or p.get("region") or "the wastes"
        w = who(p["epithet"])
        at = re.match(r"(off|near|between|in|on|out) ", region) is not None
        fill = lambda t: t.format(who=w, Who=w[0].upper() + w[1:], in_region=region if at else "over in " + region,
                                  from_region="from " + region)
        slug = re.sub(r"[^a-z0-9]+", "_", name.lower()).strip("_")
        base = {"event": "EV_BAR_TALK", "factions": SPEAKERS, "chance": 30, "repeat": 3, "one_at_a_time": True,
                "lw_if": [{"far_place": town}]}
        out.append(dict(base, id=f"fn_{slug}_dead", states=[[f[0], True]], lines=[{"say": [fill(t) for t in DEAD]}]))
        out.append(dict(base, id=f"fn_{slug}_taken", states=[[f[1], True], [f[0], False]], lines=[{"say": [fill(t) for t in TAKEN]}]))
    return {"pack": "x_far_news",
            "note": "Generated by gen_far_news.py; do not edit by hand. Garbled news of a boss's death or capture, said only in the far ring "
                    "of the boss's home (out to twice the distance the real news travels).",
            "dialogues": out}


def main():
    text = json.dumps(build(), indent=1, ensure_ascii=False) + "\n"
    if "--check" in sys.argv:
        with open(OUT, encoding="utf-8") if os.path.exists(OUT) else open(os.devnull) as fh:
            current = fh.read()
        if current != text:
            print("content/x_far_news.json is out of date: run python3 gen_far_news.py")
            return 1
        return 0
    with open(OUT, "w", encoding="utf-8") as fh:
        fh.write(text)
    print(f"wrote {OUT} ({len(json.loads(text)['dialogues'])} dialogues)")
    return 0


if __name__ == "__main__":
    sys.exit(main())

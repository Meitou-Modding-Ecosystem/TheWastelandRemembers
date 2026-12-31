"""Gossip says who it is about, and nobody talks about their own town as if it were somewhere else (three players' logs of 2026-12-22)."""
import json
import re
import unittest
from pathlib import Path

CONTENT = Path(__file__).with_name("content")
PRONOUN = re.compile(r"\b(he|she|him|her|his|hers|he's|she's|he'd|she'd|he'll|she'll)\b", re.I)
# Said by the person's own people, who all know who is meant.
OWN_PEOPLE = re.compile(r"_(local\d?|bar_local|mongrel|anti|grief)(_|$)")
OPENERS = re.compile(r"(^|[.!?] )['\"]?(I|The|A|An|They|People|Nobody|Some|Few|My|If|When|What|Who|That|You|There|Word|Folk|Someone|Somebody|"
                     r"Everyone|Not|No|So|And|But|We|Now|One|Today)\b(?!')")
DESCRIBED = re.compile(r"\b(a|an|the|every|my|any|one|that|this) \w+|\b(nobody|someone|somebody|everyone|anyone|you)\b", re.I)
SEEN = {   # read one by one: the line says enough on its own
    "No-hive, and still he obeys. We obey because we're one. What does he obey?",
    "Her mother will tear the sand apart to find her. May the one who holds Seto run fast.",
    "I miss her. I don't know how to say that. I miss the hum. I miss being part of something.",
    "Her hive turns without her. A turned hive is not a hive. We keep our drones close.",
    "Some skeleton warlord got himself dismantled. I'm told he had something valuable inside.",
}
ATLAS = json.loads((CONTENT / "x_atlas.json").read_text(encoding="utf-8"))["atlas"]
PLACES = re.compile(r"\b(" + "|".join(sorted(map(re.escape, ATLAS["places"]), key=len, reverse=True)) + r")\b")
HOME = {"hn": "The Holy Nation", "shek": "Shek Kingdom", "uc": "United Cities", "mongrel": "Mongrel"}


def gossip():
    for path in sorted(CONTENT.glob("*.json")):
        pack = json.loads(path.read_text(encoding="utf-8"))
        for dialogue in pack.get("dialogues", []) if isinstance(pack, dict) and path.name != "x_atlas.json" else []:
            if dialogue.get("event") == "EV_BAR_TALK":
                yield dialogue


def nameless(text):
    """True when "he" or "she" comes before anyone is named or described."""
    found = PRONOUN.search(text)
    if not found or text in SEEN:
        return False
    before = PLACES.sub("", text[:found.start()])   # a town is nobody ("Bast will fall without him")
    return not re.search(r"[A-Z][a-z]+", OPENERS.sub("", before)) and not DESCRIBED.search(before)


class Gossip(unittest.TestCase):
    def test_a_rumour_about_a_leader_names_them(self):
        read = 0
        for dialogue in gossip():
            if not re.match(r"b[abcd]_", dialogue["id"]) or OWN_PEOPLE.search(dialogue["id"]):
                continue
            say = dialogue["lines"][0]["say"]
            for text in [say] if isinstance(say, str) else say:
                read += 1
                self.assertFalse(nameless(text), f"{dialogue['id']}: {text}")
        self.assertGreater(read, 500)

    def test_the_check_knows_a_nameless_line(self):
        self.assertTrue(nameless("People say he speaks very little."))
        self.assertTrue(nameless("He isn't clever. He's strong."))
        self.assertTrue(nameless("Bast will fall without him."))
        self.assertFalse(nameless("The Meat Lord isn't clever. He's strong."))
        self.assertFalse(nameless("A warrior who loses should say he lost."))

    def test_outsiders_gossip_is_not_said_at_home(self):
        # "Mongrel is out in the fog and only desperate men go there", said by a guard in Mongrel.
        known = {dialogue["id"] for dialogue in gossip()}
        for dialogue in gossip():
            stem, far, _ = dialogue["id"].partition("_far")
            for slug, faction in HOME.items():
                if far and f"{stem}_{slug}" in known:
                    self.assertNotIn(faction, dialogue.get("factions") or [], dialogue["id"])


if __name__ == "__main__":
    unittest.main()

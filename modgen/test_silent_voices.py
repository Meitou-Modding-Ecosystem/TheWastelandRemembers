"""People without a line in the base game get none from us, and those who only make noises get no words (roadmap 1.0). This starts from every character in the game and asks
what the built mod can make them say. The checks before it started from our lines and missed whole routes, three times for Fogmen."""
import json
import os
import re
import unittest
from pathlib import Path

import speakers

from content import WORDLESS_PACKAGES, wordless

SHRIEK = re.compile(r"([a-z])\1{3,}", re.I)          # vanilla's own nonsense: "FLUUUUUGEN!", "HONNNNNNNNNK!"


def noise(text):
    return wordless(" ".join(t for t in text.split() if not SHRIEK.search(t)) or "Hnn")


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class SilentVoices(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        import gamedb
        cls.vanilla = gamedb.GameDB(os.environ["TWR_GAME_DATA"]).recs
        cls.built = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        cls.speakers = {}                            # (faction, character) -> what they speak from in the base game, in the built mod
        for i, recs in enumerate((cls.vanilla, cls.built)):
            for who, packages in cls.packages(recs):
                cls.speakers.setdefault(who, (set(), set()))[i].update(packages)

    @staticmethod
    def packages(recs):
        """Everyone's own packages count too: they can be placed without a squad."""
        for r in recs.values():
            if r["type"] == 1:
                yield ("", r["sid"]), speakers.refs(r, "dialogue package")
        for squad, who, _, packages in speakers.voices(recs):
            for faction in speakers.refs(squad, "faction") or [""]:
                yield (faction, who), packages

    def roots(self, recs, packages):
        return set(speakers.roots(recs, tuple(packages), {}))

    def lines(self, recs, root, character=None):
        todo, seen = [root], set()
        while todo:
            line = recs.get(todo.pop())
            if line is None or line["sid"] in seen:
                continue
            seen.add(line["sid"])
            only = {e[0] for e in line["ref"].get("is character", [])}
            if character and only and character not in only:
                continue
            todo += [e[0] for e in line["ref"].get("lines", [])]
            if line.get("int", {}).get("speaker", 0) == 0:
                yield from (v for k, v in line.get("str", {}).items() if k.startswith("text") and v)

    def ours(self, who, packages):
        faction, sid = who
        races = {e[0] for e in self.built[sid]["ref"].get("race", [])}
        for root in self.roots(self.built, packages):
            if root in self.vanilla or root not in self.built:
                continue
            ref = self.built[root]["ref"]
            need = {e[0] for e in ref.get("my faction", [])}
            race = {e[0] for e in ref.get("my race", [])}
            if (need and faction and faction not in need) or (race and races and not race & races):
                continue
            for text in self.lines(self.built, root, sid):
                yield self.built[root]["name"], text

    def names(self, sids):
        return {self.built[s]["name"] for s in sids if s in self.built}

    def test_nobody_who_only_makes_noises_gets_words_from_us(self):
        checked, spoken = set(), set()
        for who, (_, packages) in self.speakers.items():
            if who[1] in self.vanilla and self.names(packages) & WORDLESS_PACKAGES:
                checked.add(self.built[who[1]]["name"])
                spoken |= {(self.built[who[1]]["name"], *said) for said in self.ours(who, packages) if not wordless(said[1])}
        self.assertLessEqual({"Fogman", "Fog Prince", "Shrieking Bandit", "Gurgler", "Ray", "Agnu", "Stormthrall"}, checked)
        self.assertEqual(set(), spoken)

    def test_every_noisy_speaker_in_the_base_game_is_on_the_wordless_list(self):
        missed = set()
        for (_, sid), (packages, _) in self.speakers.items():
            texts = [t for root in self.roots(self.vanilla, packages) for t in self.lines(self.vanilla, root)]
            if texts and all(noise(t) for t in texts) and not self.names(packages) & WORDLESS_PACKAGES:
                missed.add((self.vanilla[sid]["name"], *sorted(self.names(packages))))
        self.assertEqual(set(), missed)

    def test_nobody_silent_in_the_base_game_gets_words_from_us(self):
        """The owner's rule (2026-12-22). Starts from every character in the game, not from a list of ours; the build runs the same check."""
        self.assertEqual(set(), speakers.given_words(self.vanilla, self.built, wordless))

    def test_the_rule_knows_who_talks(self):
        mute = {self.vanilla[s]["name"] for s in speakers.silent(self.vanilla, wordless)}
        self.assertLessEqual({"Head of Agriculture", "Rhinobot", "General Jang", "General Hat-12", "Hydraulic Knight", "Old Empire Police Captain",
                              "Screamer Unit", "Spider Foreman", "Lord Commander Epson", "Medics guard", "Legion", "Legion Scout", "Fogman",
                              "Shrieking Bandit", "Thrall"}, mute)
        # Wingwang's lines sit on his own record and a Cannibal's in raid announcements; the rest have no dialogue of their own and cut in on
        # their leader's (the first version of this rule called those silent).
        self.assertFalse({"Infinite Wingwang", "Screamer the False", "Cannibal", "Scrawny Cannibal", "Mighty Canhead", "Cannibal Chief", "Doctor",
                          "White Eyebrow Grunt", "Holy Chosen", "Machinist", "Old Man Fisher", "Bar bounty hunter"} & mute)

    def test_shrieking_bandits_do_not_cut_in_on_the_outlaws_they_follow(self):
        # Ulla Weeper and Keening Bel talk, and their crews are Shrieking Bandits: without `dumb` those answered them in plain words.
        crew = next(s for s, r in self.vanilla.items() if r["type"] == 1 and r["name"] == "Shrieking Bandit")
        self.assertTrue(self.built[crew]["bool"]["dumb"])
        loud = dict(self.built[crew], bool=dict(self.built[crew]["bool"], dumb=False))
        self.assertIn("Shrieking Bandit", {n for n, _ in speakers.given_words(self.vanilla, {**self.built, crew: loud}, wordless)})

    def test_the_rule_catches_a_voice_given_to_someone_silent(self):
        who = next(s for s, r in self.vanilla.items() if r["type"] == 1 and r["name"] == "Rhinobot")
        talks = next(s for s, r in self.vanilla.items() if r["type"] == 73 and r["name"] == "Drifter squad")
        ref = dict(self.built[who]["ref"], **{"dialogue package": [(talks, 0, 0, 0)]})
        self.assertIn("Rhinobot", {n for n, _ in speakers.given_words(self.vanilla, {**self.built, who: dict(self.built[who], ref=ref)}, wordless)})

    def test_the_helper_is_told_who_is_silent(self):
        codes = next(Path(os.environ["TWR_TALK_MOD"]).parent.rglob("lw_codes.json"))
        self.assertEqual(sorted(speakers.silent(self.vanilla, wordless)), json.loads(codes.read_text(encoding="utf-8"))["silent"])

    def test_nobody_without_a_head_talks(self):
        spoken = set()
        for who, (_, packages) in self.speakers.items():
            races = self.names(e[0] for e in self.built[who[1]]["ref"].get("race", []))
            if who[1] in self.vanilla and any("No-Head" in r for r in races):
                spoken |= {(self.built[who[1]]["name"], *said) for said in self.ours(who, packages) if not wordless(said[1])}
        self.assertEqual(set(), spoken)


class Sounds(unittest.TestCase):
    def test_a_scream_is_not_a_word(self):
        for sound in ("/WREE/! Hmmmm. *slurp*", "AIYAAAAAH! AIEEEE! FLOOOOP!", "/GLURGH/!!!", "*Nod*", "Eee? ... eeek.", "GLURRRGH!"):
            self.assertTrue(wordless(sound), sound)
        for words in ("Pole. Pole is waiting.", "MEAT! MEEAT!", "/OI/!", "He did it.", "King! GLURGH!", "HA. MINE! MINE!"):
            self.assertFalse(wordless(words), words)


if __name__ == "__main__":
    unittest.main()

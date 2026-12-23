"""The committed content/x_atlas.json must be what gen_atlas.py makes from its sources.

It drifted once (found 2026-12-13): gossip written after the last run was missing (276 lines the Atlas never caught when overheard) and
retired Gate gossip was still listened for. After changing any gossip or _atlas.json, run `python3 gen_atlas.py`."""
import json
import os
import re
import unittest

import gen_atlas


class GenAtlasTest(unittest.TestCase):
    def test_committed_atlas_matches_its_sources(self):
        with open(os.path.join(gen_atlas.CONTENT, "x_atlas.json"), encoding="utf-8") as fh:
            committed = json.load(fh)
        made = json.loads(json.dumps(gen_atlas.build(), ensure_ascii=False))
        self.assertEqual(committed == made, True, "content/x_atlas.json is stale: run python3 gen_atlas.py")

    @unittest.skipUnless(os.environ.get("TWR_GAME_DATA"), "needs TWR_GAME_DATA")
    def test_people_match_their_own_records(self):
        """Who wants them, he or she, and man or machine, against the game's character records (SWEEP.md F42: Simion and Blue Eyes were wanted
        by the wrong nation, Valtena was a woman and Tinfist a man in a machine body)."""
        import gamedb
        db = gamedb.GameDB(os.environ["TWR_GAME_DATA"])
        with open(os.path.join(gen_atlas.CONTENT, "_atlas.json"), encoding="utf-8") as fh:
            people = json.load(fh)["people"]
        nations = {"The Holy Nation": r"Holy Nation", "United Cities": r"United Cities|the Cities", "Shek Kingdom": r"\bShek\b", "Flotsam Ninjas": r"Flotsam"}
        wrong, checked = [], 0
        for name, page in people.items():
            records = db.find("character", name)
            if not records:
                continue                                    # one of ours
            record, checked = records[-1], checked + 1
            text = f"{page.get('about', '')} {page.get('wanted_for', '')}"
            bounties = {(db.get(e[0]) or {}).get("name") for e in record["ref"].get("bounty factions", [])}
            for nation, words in nations.items():
                if re.search(words, page.get("wanted_for") or "") and nation not in bounties:
                    wrong.append(f"{name}: not wanted by {nation}")
            chance = record["int"].get("female chance", 0)
            if chance == 0 and re.search(r"\b(she|her)\b", text, re.I) or chance == 100 and re.search(r"\b(he|him|his)\b", text, re.I):
                wrong.append(f"{name}: he or she")
            races = {(db.get(e[0]) or {}).get("name", "") for e in record["ref"].get("race", [])}
            if races and all("Skeleton" in r for r in races) and re.search(r"\bman\b", text):
                wrong.append(f"{name}: a Skeleton, not a man")
        self.assertGreater(checked, 35)
        self.assertEqual([], wrong)


if __name__ == "__main__":
    unittest.main()

import json
import subprocess
import unittest
from pathlib import Path

import builder
import record_ids

HERE = Path(__file__).parent


class StableIds(unittest.TestCase):
    """Saves keep our records by id: an update must not move a named record (play test 2026-12-05: a katana became a dialogue line)."""

    def build(self, extra_first=False):
        b = builder.ModBuilder("Fixture")
        if extra_first:   # new content compiled before the old: the counter shifts everything after it
            b.dialogue("new_talk", [(b.line(["New."]), 0)])
        talk = b.dialogue("old_talk", [(b.line(["Old."], refs={"set variable": [(b.variable("flag", 0), 1)]}), 0)])
        return b, talk

    def test_a_named_record_keeps_its_id_when_content_is_added_before_it(self):
        registry = {}
        old, old_talk = self.build()
        first, _ = record_ids.plan(old.records, old.file, registry)
        new, new_talk = self.build(extra_first=True)
        second, grew = record_ids.plan(new.records, new.file, registry)
        self.assertNotEqual(old_talk, new_talk)              # the raw counter moved it
        self.assertEqual(first[old_talk], second[new_talk])  # the pinned id did not
        self.assertTrue(grew)                                # "new_talk" got a fresh number

    def test_numbered_sub_records_live_above_every_named_id(self):
        b, _ = self.build()
        mapping, _ = record_ids.plan(b.records, b.file, {})
        recs = record_ids.apply(b.records, mapping)
        for r in recs:
            n = int(r["sid"].split("-", 1)[0])
            if r["name"].startswith(("DIALOGUE_LINE", "DIALOG_ACTION")):
                self.assertGreaterEqual(n, record_ids.ANON_BASE)
                self.assertTrue(r["name"].endswith(str(n)))
            else:
                self.assertLess(n, record_ids.ANON_BASE)

    def test_references_follow_the_new_ids(self):
        b, talk = self.build()
        mapping, _ = record_ids.plan(b.records, b.file, {})
        recs = {r["sid"]: r for r in record_ids.apply(b.records, mapping)}
        root = recs[mapping[talk]]
        for sid, *_ in root["ref"]["lines"]:
            self.assertIn(sid, recs)

    def test_the_steam_build_ids_are_still_pinned(self):
        # seeded from 20261203cd3 (Steam): these must never change, or players' items turn into other records
        ids = json.loads((HERE / "record_ids.json").read_text(encoding="utf-8"))["LivingWasteland.mod"]["ids"]
        self.assertEqual(15783, ids["4|Keepsake of the Fallen (9)|0"])
        self.assertEqual(12694, ids["2|Old Empire Katana|0"])
        self.assertGreaterEqual(len(ids), 6860)
        for key, n in ids.items():
            self.assertLess(n, record_ids.ANON_BASE, key)

    def test_the_registry_never_loses_or_moves_an_entry(self):
        # against the last committed registry: entries may be added, never changed or removed
        try:
            old = subprocess.run(["git", "show", "HEAD:modgen/record_ids.json"], cwd=HERE, capture_output=True, text=True, check=True).stdout
        except (subprocess.CalledProcessError, FileNotFoundError):
            self.skipTest("no committed registry yet")
        before = json.loads(old)["LivingWasteland.mod"]["ids"]
        now = json.loads((HERE / "record_ids.json").read_text(encoding="utf-8"))["LivingWasteland.mod"]["ids"]
        changed = {k: (v, now.get(k)) for k, v in before.items() if now.get(k) != v}
        self.assertEqual({}, changed)

    def test_dropped_trophies_survive_their_zone_unloading(self):
        # a warrant dropped by a beaten crew and a keepsake dropped beside a full bag (Trophies.cs) lie loose on the ground: from Meitou
        # c8ed4944e (#2070) a loose item goes when its zone unloads unless its ITEM record's int "persistent" is 3 (kept anywhere)
        pack = json.loads((HERE / "content" / "trophies.json").read_text(encoding="utf-8"))
        items = {i["name"]: i for i in pack["lore_items"]}
        for name in (pack["keepsake"], pack["warrant"]):
            self.assertEqual(3, items[name]["int"].get("persistent"), name)


if __name__ == "__main__":
    unittest.main()

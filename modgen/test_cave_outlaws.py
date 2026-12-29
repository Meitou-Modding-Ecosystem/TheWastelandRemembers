"""Cave outlaws (content/zz_zcave_outlaws.json, roadmap 2.132): only in the world with Excavation loaded, so nothing may give them away without it."""
import glob
import json
import os
import re
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
PACK = "zz_zcave_outlaws.json"


def load(name):
    with open(os.path.join(HERE, "content", name), encoding="utf-8") as f:
        return json.load(f)


class CaveOutlawPack(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.pack = load(PACK)
        cls.names = [o["name"] for o in cls.pack["outlaws"]]

    def test_every_one_lives_in_a_cave_and_is_a_meitou_outlaw(self):
        self.assertTrue(self.pack["meitou_only"])
        self.assertTrue(all(o.get("cave") is True and o["zones"] and not o.get("biomes") and not o.get("successor") for o in self.pack["outlaws"]))

    def test_talk_of_a_living_one_waits_for_their_cave(self):
        for d in self.pack["dialogues"]:
            if d["event"] != "EV_BAR_TALK":
                self.assertIn("in_cave", d["lw_if"][0])              # what they say of their cave is said in it, or (Dol-Ket) for want of it
                self.assertEqual([d["lw_if"][0]["in_cave"]], d["characters"])
                self.assertIn(d["characters"][0], self.names)
                continue
            true = [s for s, on in d["states"] if on]
            if true:
                self.assertRegex(true[0], "(killed|imprisoned) by player$")
                continue
            who = d["lw_if"][0]["cave"]
            self.assertIn(who, self.names)
            self.assertIn([f"{who} killed by player", False], d["states"])

    def test_no_other_pack_speaks_of_them(self):
        for path in glob.glob(os.path.join(HERE, "content", "*.json")):
            if os.path.basename(path) in (PACK, "x_atlas.json"):
                continue
            with open(path, encoding="utf-8") as f:
                self.assertIsNone(re.search("|".join(self.names), f.read()), path)

    def test_the_file_comes_after_every_other_outlaw(self):
        """The camps are numbered in file order, and saves keep a camp by its number."""
        others = [os.path.basename(p) for p in glob.glob(os.path.join(HERE, "content", "*.json"))
                  if os.path.basename(p) != PACK and not os.path.basename(p).startswith("_") and load(os.path.basename(p)).get("outlaws")]
        self.assertLess(max(others), PACK)


class CaveOutlawBuild(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        mod = os.environ.get("TWR_TALK_MOD")
        if not mod or not os.environ.get("TWR_GAME_DATA"):
            raise unittest.SkipTest("TWR_TALK_MOD and TWR_GAME_DATA not set")
        import gamedb
        cls.recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[mod]).recs
        with open(os.path.join(os.path.dirname(mod), "lw_codes.json"), encoding="utf-8") as f:
            cls.codes = json.load(f)
        cls.names = [o["name"] for o in load(PACK)["outlaws"]]
        cls.camps = {c["name"]: c for c in cls.codes["camps"]}

    def test_on_no_spawn_list(self):
        squads = {self.camps[n]["squad"] for n in self.names}
        listed = [r["name"] for r in self.recs.values() for key, entries in r["ref"].items() if key == "homeless spawns" for e in entries if e[0] in squads]
        self.assertEqual([], listed)

    def test_the_helper_knows_them_as_cave_outlaws_who_send_nobody(self):
        for n in self.names:
            camp = self.camps[n]
            self.assertTrue(camp["cave"])
            self.assertTrue(camp["biomes"])
            self.assertIsNone(camp["reprisal"])
        self.assertEqual(set(self.names), {c["name"] for c in self.codes["camps"] if c.get("cave")})

    def test_the_atlas_knows_who_they_are_and_that_they_live_in_a_cave(self):
        people = self.codes["atlas"]["people"]
        for n in self.names:
            self.assertEqual(self.camps[n]["character"], people[n]["id"])
            self.assertTrue(people[n]["cave"])

    def test_talk_of_a_living_one_carries_the_reach_condition(self):
        reach = {c["name"]: c for c in self.codes["campNews"]["outlaws"]}
        by_name = {r["name"]: r for r in self.recs.values() if r["type"] == 18}
        for d in load(PACK)["dialogues"]:
            for c in d.get("lw_if", []):
                asked = [self.recs[e[0]] for e in by_name[d["id"]]["ref"]["conditions"]]
                code = reach[c["cave"]]["newsReach"] if "cave" in c else reach[c["in_cave"]]["inCave"]
                self.assertTrue(any(code in r["int"].values() for r in asked), d["id"])

    def test_nothing_in_a_cave_is_a_record_the_game_deleted(self):
        """The game's files keep records marked REMOVED, and a game doesn't load those: Dol-Ket's first repair bed was one."""
        for o in load(PACK)["outlaws"]:
            for b in o["furniture"] + ([o["lamp"]] if o.get("lamp") else []):
                live = [r for r in self.recs.values() if r["type"] == 0 and r["name"] == b and not r["bool"].get("REMOVED")]
                self.assertTrue(live, b)

    def test_none_of_them_has_a_patrol_to_walk(self):
        """Seen on the bench: with her kind's patrol, Hettie Crale's people walked straight out of the cave."""
        for n in self.names:
            jobs = [self.recs[e[0]]["name"] for e in self.recs[self.camps[n]["squad"]]["ref"]["AI packages"]]
            self.assertEqual(["robot static aggressive"], jobs)

    def test_each_cave_has_its_things_and_a_note_to_read(self):
        for n in self.names:
            camp = self.camps[n]
            self.assertTrue(all(self.recs[b]["type"] == 0 for b in [*camp["furniture"], *([camp["lamp"]] if "lamp" in camp else [])]))
            note = self.recs[camp["note"]]
            self.assertGreater(len(note["str"]["description"]), 100)
            self.assertTrue(all(self.recs[g["item"]]["type"] == 4 for g in camp.get("goods", []) + camp.get("stores", [])))

    def test_mercys_cages_hold_people_the_game_gives_a_voice(self):
        """The owner, 2026-12-28: "runaways in cages... She should also"."""
        camp = self.camps["Hettie Crale"]
        squad = self.recs[camp["guests"]]
        who = {e[0] for key in ("leader", "squad") for e in squad["ref"][key]}
        self.assertEqual(["Slave escapee Holy Nation"], [self.recs[w]["name"] for w in who])
        self.assertTrue(self.recs[next(iter(who))]["ref"]["dialogue package"])
        cages = [b for b in camp["furniture"] if self.recs[b]["name"] == "Prisoner Cage"]
        self.assertEqual(len(cages), 1 + squad["ref"]["squad"][0][1])
        self.assertEqual(cages, camp["furniture"][:len(cages)])                          # at the back wall, and a small cave leaves out the rest first

    def test_harrigans_larder_holds_what_his_list_says(self):
        """The owner, 2026-12-28: "There should be" food in a container in his cave. Whoever reads the list can go and count."""
        camp = self.camps["Wilmot Harrigan"]
        held = {self.recs[g["item"]]["name"]: g["count"] for g in camp["stores"]}
        text = self.recs[camp["note"]]["str"]["description"]
        for words, item, n in (("Eleven sacks of flour", "Strawflour", 11), ("Twelve dried fish", "Dried Fish", 12), ("Four hams", "Dried Meat", 4)):
            self.assertIn(words, text)
            self.assertEqual(n, held[item])
        boxes = {self.recs[b]["name"] for b in camp["furniture"] if self.recs[b]["bool"].get("has inventory")}
        self.assertEqual({"General Storage Boxes", "Metal Chest", "Large Barrels"}, boxes)
        self.assertEqual("General Storage Boxes", self.recs[camp["furniture"][0]]["name"])      # a small cave leaves the last pieces out, never the larder


if __name__ == "__main__":
    unittest.main()

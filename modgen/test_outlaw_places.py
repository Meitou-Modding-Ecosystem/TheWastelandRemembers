"""Where people say an outlaw is must be where the outlaw's band can be (SWEEP.md F31): Meitou places them by "zones", and tips used to name the
terrain list ("biomes") it never reads, or a terrain name that is on no map."""
import json
import os
import re
import unittest

from test_outlaw_zones import outlaws

HERE = os.path.dirname(os.path.abspath(__file__))
CONTENT = os.path.join(HERE, "content")
ABOUT = ("outlaws.json", "quest_chains_outlaws.json", "quest_investigations.json", "recruits.json", "x_world_news.json", "x_outlaw_gossip.json",
         "x_rumours.json", "zz_starter_bounties.json")
# regions of the game's map the packs talk about
REGIONS = ["Arm of Okran", "Ashlands", "Bast", "Berserker Country", "Bonefields", "Border Zone", "Cannibal Plains", "Crags", "Darkfinger", "Deadlands",
           "Dreg", "Floodlands", "Fog Islands", "Great Desert", "Greenbeach", "Greyshelf", "Heng", "Hidden Forest", "Okran's Gulf", "Okran's Pride",
           "Okran's Valley", "Outlands", "Purple Sands", "Shem", "Shrieking Forest", "Sinkuun", "Skinner's Roam", "Sonorous Dark", "Spider Plains", "Spine Canyon",
           "Stenn Desert", "Stobe's Gamble", "Stobe's Garden", "Stormgap Coast", "Swamp", "Vain", "Venge"]
# "Talk to the Swamp first": who to ask, not where he is
WHO_TO_ASK = {("Orrin Vask", "Swamp")}
# ground types from the terrain files: on no map, so useless as directions
NOWHERE = re.compile(r"Dark Fingers?|Robot Graveyard|[Oo]ld [Pp]its|Red Coast|red coast|Old Beach|old beach|robot yards|desert mountains|Northern Flats|"
                     r"northern flats|[Ff]loodwastes|Blister Sands|bone plains|mud country")


def strings(node, where=""):
    if isinstance(node, dict):
        own = node.get("id") if isinstance(node.get("id"), str) else node.get("name")
        where = own if isinstance(own, str) else where
        for key, value in node.items():
            if key not in ("biomes", "zones", "note", "notes"):
                yield from strings(value, where)
    elif isinstance(node, list):
        for value in node:
            yield from strings(value, where)
    elif isinstance(node, str):
        yield where, node


def slug(name):
    return re.sub(r"[^a-z]+", "_", name.lower()).strip("_")


class OutlawPlaces(unittest.TestCase):
    def setUp(self):
        self.said = []
        for name in ABOUT:
            with open(os.path.join(CONTENT, name), encoding="utf-8") as f:
                self.said += [(name, where, text) for where, text in strings(json.load(f))]

    def test_nobody_sends_the_squad_to_a_place_on_no_map(self):
        self.assertEqual([], [x for x in self.said if NOWHERE.search(x[2])])

    def test_a_tip_about_an_outlaw_names_a_region_they_are_in(self):
        wrong, checked = [], 0
        for o in outlaws():
            zones = " ".join(o["zones"])
            for file, where, text in self.said:
                if o["name"] not in text and slug(o["name"]) not in where:
                    continue
                for region in REGIONS:
                    if (o["name"], region) in WHO_TO_ASK:
                        continue
                    if re.search(rf"\b{re.escape(region)}\b", text):
                        checked += 1
                        if region not in zones:
                            wrong.append((o["name"], file, where, text))
        self.assertGreater(checked, 250)
        self.assertEqual([], wrong)


if __name__ == "__main__":
    unittest.main()

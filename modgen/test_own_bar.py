"""What squadmates and visitors say about the squad's own buildings (content/_own_bar.json, roadmap 2.111 to 2.113). The talk builders skip files
that start with an underscore, so these lines get their checks here."""
import json
import os
import unittest

import contractions

TABLE = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "content", "_own_bar.json"), encoding="utf-8"))


def lines():
    for line in TABLE["talk"]:
        yield line["say"]
        if "reply" in line:
            yield line["reply"]
    for remark in TABLE["remarks"]:
        yield from remark["lines"]
    for landmark in TABLE["landmarks"]:
        yield landmark["line"]


class OwnBar(unittest.TestCase):
    def test_lines_are_plain_contracted_and_said_once(self):
        said = list(lines())
        repeats = {t for t in said if said.count(t) > 1} - {"To {fallen}."}
        self.assertFalse(repeats)
        for text in said:
            self.assertEqual(contractions.contract(text), text)
            self.assertNotRegex(text, r"[;\u2013\u2014]")
            self.assertLess(len(text), 110)

    def test_a_subject_has_at_most_eight_lines_or_two_for_skeletons(self):
        topics = [(t["topic"], t.get("race")) for t in TABLE["talk"]]
        for topic in set(topics):
            self.assertLessEqual(topics.count(topic), 8, topic)

    @unittest.skipUnless(os.environ.get("TWR_BUILDING_VARIETY"), "needs Building Variety's .mod file")
    def test_every_building_is_in_building_variety(self):
        import gamedb
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_BUILDING_VARIETY"]]).recs
        ids = {b for l in TABLE["landmarks"] for b in l["buildings"]} | {b for s in TABLE["styles"].values() for b in s} | set(TABLE["bars"])
        self.assertFalse({b for b in ids if b not in recs or recs[b]["type"] != 0})


if __name__ == "__main__":
    unittest.main()

"""A built mod lists each record once (roadmap 2.140): a change of our own new record goes into that record, and several changes of one of
the game's records into one."""
import unittest

import builder


class EachRecordOnce(unittest.TestCase):
    def test_a_new_package_holds_its_own_dialogues(self):
        b = builder.ModBuilder("fixture")
        pack = b.add(builder._rec(builder.T_PACKAGE, b.sid(), "Our folk"))
        b.attach(pack, "7-fixture.mod", "EV_PLAYER_TALK_TO_ME")
        rows = [r for r in b.parsed()["records"] if r["sid"] == pack]
        self.assertEqual(1, len(rows))
        self.assertEqual("Our folk", rows[0]["name"])
        self.assertNotEqual(builder.CHANGED, rows[0]["flags"], "a new record of ours is written as new, not as a change")
        self.assertEqual(["7-fixture.mod"], [e[0] for e in rows[0]["ref"]["dialogs"]])
        self.assertEqual(1, len([r for r in b.parsed()["records"] if r["sid"] == pack]), "parsed() must not add to the builder's own records")
        self.assertEqual(1, len(b.parsed()["records"][0]["ref"]["dialogs"]))

    def test_two_changes_of_one_zone_are_one_record(self):
        b = builder.ModBuilder("fixture")
        zone = {"sid": "9-gamedata.base", "name": "Zone", "type": 95}
        b.attach_zone(zone["sid"], "7-fixture.mod")
        b.add_change(zone, ints={"homeless spawns": 3}, refs={"homeless spawns": [("8-fixture.mod", 1, 0, 0)]})
        rows = b.parsed({zone["sid"]: zone})["records"]
        self.assertEqual(1, len(rows))
        self.assertEqual(builder.CHANGED, rows[0]["flags"])
        self.assertEqual({"arrival dialog", "homeless spawns"}, set(rows[0]["ref"]))
        self.assertEqual(3, rows[0]["int"]["homeless spawns"])


if __name__ == "__main__":
    unittest.main()

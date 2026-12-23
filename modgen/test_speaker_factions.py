"""Every speaker list names at least one faction somebody belongs to (speaker_factions.py). Needs TWR_GAME_DATA."""
import os
import unittest

import speaker_factions


class FakeDb:
    def __init__(self, recs):
        self.recs = {r["sid"]: dict(r, ref=r.get("ref", {})) for r in recs}


def rec(sid, kind, name, **ref):
    return {"sid": sid, "type": kind, "name": name, "ref": {k.replace("_", " "): [(v, 0, 0, 0) for v in vs] for k, vs in ref.items()}}


class Membership(unittest.TestCase):
    def test_a_town_faction_counts_only_through_residents_without_their_own(self):
        db = FakeDb([
            rec("f1", 10, "Fisher"), rec("f2", 10, "Old Machines"), rec("f3", 10, "Exile"),
            rec("s1", 52, "cheat police", faction=["f2"]), rec("s2", 52, "cat lon"),
            rec("t1", 13, "Dead Fishing Village", faction=["f1"], residents=["s1"]),
            rec("t2", 13, "Cat-Lon's Exile", faction=["f3"], residents=["s2"]),
        ])
        self.assertEqual({"Old Machines", "Exile"}, speaker_factions.factions_with_members(db))


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA"), "TWR_GAME_DATA not set")
class Content(unittest.TestCase):
    def test_every_speaker_list_has_someone_to_say_it(self):
        import gamedb
        found = speaker_factions.dead_speakers(gamedb.GameDB(os.environ["TWR_GAME_DATA"]))
        self.assertEqual([], [f"{f}: {c}: {', '.join(fl)}" for f, c, fl in found])


if __name__ == "__main__":
    unittest.main()

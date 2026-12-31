"""Named outlaws join their zones' wild-squad spawn lists, so a gang outclassing everything native to a zone turns up there again and
again (Aldous Peel's Skin Bandits in Skinner's Roam, next to the Hub: Lambda!'s report, build de). Each outlaw's strongest henchman must
be no stronger than the zone's strongest native squad member, unless the zone already spawns the outlaw's faction, and a zone with no
native spawns at all would be the outlaw's alone. Pairs reviewed and kept are listed with the reason."""
import json
import os
import re
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
FILES = ("outlaws.json", "recruits.json", "zz_starter_bounties.json")

# (outlaw, zone): why it stays
REVIEWED = {
    ("Tobin Greycap", "Arm of Okran"): "a starter bounty: one leader and 1-2 hungry bandits, meant to be found early",
    ("Hodd Crake", "Darkfinger"): "a cannibal hunter in cannibal country, far west of any start",
    ("Cuddy Pell", "Fog Islands"): "1-2 drifters at about 5% of the zone, where Fogmen already take the unwary",
    ("Maruka Tal-Khesh", "Berserker Country"): "Kral's Chosen among the Berserkers: late-game ground",
    ("Mister Tuppence", "Deadlands"): "robot lands: their machines carry no combat stats, and the zone is endgame",
    ("Mister Tuppence", "Venge"): "robot lands: their machines carry no combat stats, and the zone is endgame",
}


def outlaws():
    for name in FILES:
        with open(os.path.join(HERE, "content", name), encoding="utf-8") as f:
            data = json.load(f)
        for value in data.values():
            if isinstance(value, list):
                for o in value:
                    if isinstance(o, dict) and o.get("squad_template") and o.get("zones"):
                        yield o


class OutlawZoneTests(unittest.TestCase):
    def test_no_outlaw_outclasses_the_zones_it_spawns_in(self):
        kdata = os.environ.get("TWR_GAME_DATA")
        if not kdata:
            self.skipTest("TWR_GAME_DATA not set")
        import gamedb
        db = gamedb.GameDB(kdata, masters_only=True)

        def combat(sid):
            return ((db.get(sid) or {}).get("int") or {}).get("combat stats", 0)

        def faction(squad):
            f = squad["ref"].get("faction", [])
            return (db.get(f[0][0]) or {}).get("name") if f else None

        found = []
        for o in outlaws():
            hench = max([combat(db.find("character", h)[-1]["sid"]) for h, _, _ in o.get("henchmen", [])] or [0])
            for zname in o["zones"]:
                if (o["name"], zname) in REVIEWED:
                    continue
                native = []
                for sid, *_ in db.find("zone", zname)[-1]["ref"].get("homeless spawns", []):
                    squad = db.get(sid)
                    # world-state spawns (a boss dead or jailed) are named for it in the game data
                    if squad and not re.search(r"\((\w+ )?(dead|override)", squad["name"]):
                        native.append(squad)
                if not native:
                    found.append(f"{o['name']} is the only wild squad in {zname}")
                    continue
                if o.get("faction") in {faction(s) for s in native}:
                    continue
                strongest = max(combat(m[0]) for s in native for m in s["ref"].get("squad", []) + s["ref"].get("leader", []))
                if hench > strongest:
                    found.append(f"{o['name']}'s henchmen (combat {hench}) outclass everything native to {zname} (combat {strongest})")
        self.assertEqual([], found)

    def test_reviewed_pairs_still_exist(self):
        listed = {(o["name"], z) for o in outlaws() for z in o["zones"]}
        self.assertEqual(set(), set(REVIEWED) - listed)


if __name__ == "__main__":
    unittest.main()

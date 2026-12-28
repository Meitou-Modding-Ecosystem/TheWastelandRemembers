"""An outlaw made from a mercenary doesn't sell bodyguards (the real-world bench, 2026-12-27: Cuddy Pell offered it from the player's cage)."""
import os, unittest


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class OutlawsNotForHire(unittest.TestCase):
    def test_no_outlaw_of_ours_reaches_the_hire(self):
        import gamedb, json
        from pathlib import Path
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        hire = {r["sid"] for r in recs.values() if r["name"] in ("mercenary shop", "merc contract betrayal")}
        packages = {r["sid"] for r in recs.values() if r["type"] == 73 and any(e[0] in hire for e in r["ref"].get("dialogs", []))}
        self.assertTrue(packages)
        content = Path(__file__).parent / "content"
        named = [o for f in ("outlaws.json", "recruits.json", "zz_starter_bounties.json") for o in json.loads((content / f).read_text())["outlaws"]]
        names = {o["name"] for o in named} | {o["successor"]["name"] for o in named if o.get("successor")}
        ours = {r["sid"]: r for r in recs.values() if r["src"] == "LivingWasteland.mod"}
        people = {s for s, r in ours.items() if r["type"] == 1 and r["name"] in names}
        self.assertGreater(len(people), 60)
        selling = [r["name"] for s, r in ours.items() if s in people and any(e[0] in packages for e in r["ref"].get("dialogue package", []))]
        selling += [r["name"] for r in ours.values() if r["type"] == 52 and any(e[0] in packages for e in r["ref"].get("dialog leader", []))
                    and (any(e[0] in people for e in r["ref"].get("leader", [])) or r["name"].endswith(" reprisal"))]
        self.assertEqual([], selling)
        # and those who lost it still have everything we give the mercenaries
        mercs = next(r for r in recs.values() if r["type"] == 73 and r["name"] == "mercenary guild")
        own = next(r for r in recs.values() if r["name"] == "LW outlaw mercenary")
        self.assertEqual({e[0] for e in mercs["ref"]["dialogs"]} - hire, {e[0] for e in own["ref"]["dialogs"]})


if __name__ == "__main__":
    unittest.main()

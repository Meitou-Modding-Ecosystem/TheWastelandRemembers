import json
import os
import unittest
from pathlib import Path

HERE = Path(__file__).parent

# Dialogue packages whose speakers live only in some towns (read from the game data, 2026-12-17: squads carrying the package or a
# character with it, and the towns that list those squads or belong to a faction listing them as residents). A quest step that only runs on one of them must say where to look
# (Geotanasy couldn't find "an Empire farmer" for Boss Simion, roadmap 2.109).
PLACES = {
    "Shek shopkeep": ["Admag", "Squin", "Last Stand"],
    "Cannibal Hunter": ["The Bastion", "World's End"],
    "slave shop trader": ["Slave Markets", "Eyesocket", "Stoat", "Heft"],
    "Holy Priest": ["Rebirth", "Blister Hill", "Stack"],
    "Holy Nation Paladin": ["patrol"],
    "Empire escaped slave": ["Mourn"],
    "Holy Nation escaped slave": ["The Hub"],
    "Shek Gate Guard": ["Admag", "Squin", "The Great Fortress", "Last Stand"],
    "Empire Farmer": ["farm shop", "Bark", "Stoat", "Heft", "Brink"],
    "swamper barman": ["Shark"],
    "Skeleton town resident": ["Black Desert City"],
    "Npc TOUGH Merc Basic 1": ["bar"],
    "Npc HIVER Worker - Complete Package": ["Hive Village", "Western Hive"],
}


def chains():
    for path in sorted((HERE / "content").glob("quest_chains*.json")):
        stack = [json.loads(path.read_text(encoding="utf-8"))]
        while stack:
            item = stack.pop()
            if isinstance(item, dict):
                if "id" in item and isinstance(item.get("steps"), list):
                    yield item
                stack.extend(item.values())
            elif isinstance(item, list):
                stack.extend(item)


class JobStepsSayWhere(unittest.TestCase):
    def test_a_step_with_speakers_in_few_towns_names_where_to_look(self):
        checked = 0
        for chain in chains():
            texts = chain.get("job_steps") or []
            for index, step in enumerate(chain["steps"]):
                if not isinstance(step, dict) or not step.get("narrow"):
                    continue
                for package in step.get("packages") or []:
                    if package not in PLACES:
                        continue
                    checked += 1
                    text = " ".join(texts[index]) if index < len(texts) else ""
                    with self.subTest(chain=chain["id"], package=package):
                        self.assertTrue(any(place in text for place in PLACES[package]),
                                        f"{chain['id']}: job step '{text}' names none of {PLACES[package]}")
        self.assertGreaterEqual(checked, 12)


# A hive merchant is any of three packages in the game data (read 2026-12-21): "Hiver Merchant " (the mats and crops caravan leaders),
# "Hiver Merchant Lantern" (the Hive Caravan Boss, leader of the plain Hiver Merchant caravan in the Great Desert, Heng, Vain and
# Flats Lagoon) and "hive shopkeeper" (the Hive Trader in hive villages). Sonsee found a caravan leader near Venge who knew nothing
# because the Fogmen job named only the first.
HIVE_MERCHANTS = {"Hiver Merchant ", "Hiver Merchant Lantern", "hive shopkeeper"}


def quest_steps():
    for path in sorted((HERE / "content").glob("*.json")):
        stack = [json.loads(path.read_text(encoding="utf-8"))]
        while stack:
            item = stack.pop()
            if isinstance(item, dict):
                for step in item.get("steps") or [] if "id" in item else []:
                    if isinstance(step, dict):
                        yield item["id"], step
                stack.extend(item.values())
            elif isinstance(item, list):
                stack.extend(item)


class HiveMerchantSteps(unittest.TestCase):
    def test_a_step_for_a_hive_merchant_takes_every_hive_merchant(self):
        checked = 0
        for quest, step in quest_steps():
            named = HIVE_MERCHANTS & set(step.get("packages") or [])
            if not named:
                continue
            checked += 1
            with self.subTest(quest=quest):
                self.assertEqual(HIVE_MERCHANTS, named)
        self.assertGreaterEqual(checked, 2)


def is_offer(name):
    return name.endswith("_offer") or name.endswith(" - offer")


def unheard_offers(recs):
    """Our job and contract offers that no package and no character carries in the built data."""
    from gamedb import T
    heard = set()
    for r in recs.values():
        if r["type"] == T["package"]:
            heard.update(e[0] for e in r["ref"].get("dialogs", ()))
        elif r["type"] == T["character"]:
            heard.update(e[0] for e in r["ref"].get("dialogue", ()))
    return {r["name"] for sid, r in recs.items() if r["type"] == T["dialogue"] and is_offer(r["name"]) and sid not in heard}


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA"), "TWR_GAME_DATA not set")
class StepsReachTheirFaction(unittest.TestCase):
    def test_a_step_for_a_faction_alone_is_heard_by_more_than_a_squad_or_two(self):
        # Roadmap 2.139: "Ask a drifter" reached one plastic surgeon; the roaming drifters carry their own "Drifter squad" package.
        import gamedb
        import speaker_factions
        voices = speaker_factions.faction_voices(gamedb.GameDB(os.environ["TWR_GAME_DATA"]))
        def thin(faction):
            heard, members = voices.get(faction, (0, 0))
            return heard < 3 and heard * 4 < members

        found = sorted({f"{qid}: {f} {voices[f]}" for qid, step in quest_steps()
                        if not (step.get("packages") or step.get("characters")) for f in step.get("factions", ()) if thin(f)})
        self.assertEqual([], found)


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "TWR_GAME_DATA or TWR_TALK_MOD not set")
class OffersHaveGivers(unittest.TestCase):
    def test_every_job_offer_is_carried_by_someone_in_the_built_mod(self):
        # Roadmap 2.139: the business filter had stripped 20 job offers and 12 contract offers from every package that carried them.
        import gamedb
        unheard = unheard_offers(gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs)
        self.assertEqual(set(), unheard)


    # Vanilla places them nowhere (removed or unused characters); their lines wait for a mod that does.
    NOWHERE = ("bd_ck_",)

    def test_everything_we_wrote_can_be_said_by_somebody_the_game_places(self):
        # Carried is not said. A gate, a faction nobody with that package belongs to, or business on every carrier had left eight Swamp jobs, the
        # Cannibal Hunters' two and their contracts with nobody to give them (2026-12-22).
        import gamedb
        import meitou_target
        import speakers
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        codes = next(Path(os.environ["TWR_TALK_MOD"]).parent.rglob("lw_codes.json"))
        business = json.loads(codes.read_text(encoding="utf-8"))["business"]
        gate = {r["sid"] for r in recs.values() if r["int"].get("condition name") == meitou_target.BUSINESS_SPEAKER_CODE}
        ours = {e[0] for r in recs.values() if r["type"] in (1, 73) for key in ("dialogs", "dialogue") for e in r["ref"].get(key, [])
                if e[0].endswith("-LivingWasteland.mod") and e[0] in recs}
        waits = {o for o in ours if any(e[0] in gate for e in recs[o]["ref"].get("conditions", []))}
        self.assertTrue(waits)
        said = speakers.heard(recs, waits, lambda squad, who, lead: who in business["speakers"]
                              or squad in business["leaderSquads" if lead else "memberSquads"])
        self.assertEqual([], sorted(recs[o]["name"] for o in ours - said if not recs[o]["name"].startswith(self.NOWHERE)))


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class DeathsMeitouKeepsNoStateFor(unittest.TestCase):
    def test_nothing_of_ours_waits_on_the_death_of_someone_who_is_not_unique(self):
        # Meitou keeps world states for unique characters only; the squad's own kill record answers for the rest, and it keeps the name of a
        # character without "unique" only when a title names them (Notoriety.TitleTarget).
        import gamedb
        import meitou_target
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        dead = {r["sid"]: recs[e[0]]["name"] for r in recs.values() if r["type"] == gamedb.T["world_state"]
                for e in r["ref"].get("NPC is", []) if e[1] == 0 and not recs[e[0]]["bool"].get("unique")}
        self.assertIn("Fog Prince", dead.values())
        self.assertEqual([], [r["name"] for r in recs.values() if any(e[0] in dead for e in r["ref"].get("world state", []))])
        titles = json.loads((Path(__file__).parent / "content" / "notoriety.json").read_text(encoding="utf-8"))["titles"]
        named = {n for t in titles for x in [t.get("target"), *(t.get("targets") or [])] if x for n in x.split("|")}
        self.assertEqual(set(), set(dead.values()) - named)


if __name__ == "__main__":
    unittest.main()

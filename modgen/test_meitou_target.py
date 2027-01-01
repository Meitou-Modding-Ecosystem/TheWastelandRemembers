"""Synthetic record check for the Meitou dialogue converter (no vanilla files needed)."""
import json
import os
import re
import sys
import types
import unittest
from pathlib import Path

# builder writes through fcs_writer only when it exports a file. The snapshot lacks that tool.
sys.modules.setdefault("fcs_writer", types.ModuleType("fcs_writer"))

import builder
import gamedb
import content
from gamedb import T
import meitou_target


class PrisonerHandins(unittest.TestCase):
    def test_holy_nation_bounty_leaves_the_rebirth_sale_available(self):
        pack = content.load_pack(Path(__file__).with_name("content") / "captives.json")
        offer = next(dialogue for dialogue in pack["dialogues"] if dialogue["id"] == "pc_buy_hn")
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: ["Holy Nation Paladin"]
        compiler.build_dialogue(offer)
        manifest = meitou_target.convert([b], lw_marks=getattr(compiler, "lw_marks", []))
        records = {record["sid"]: record for record in b.records}
        root = next(record for record in b.records if record["name"] == offer["id"])
        checks = {(records[sid]["int"]["condition name"], value) for sid, value, *_ in root["ref"]["conditions"]}
        self.assertIn((manifest["atRebirth"], 0), checks)


class CarriedCaptives(unittest.TestCase):
    # #3031: Anti-Slavers called the squad slavers, with heat, while the squad carried its own downed member. The vanilla condition counts
    # anyone carried; each root that asks for it also asks that the carried person is not of the carrier's own faction.
    def test_a_slaving_accusation_also_checks_the_carried_person_is_a_stranger(self):
        pack = content.load_pack(Path(__file__).with_name("content") / "heat.json")
        accusation = next(dialogue for dialogue in pack["dialogues"] if dialogue["id"] == "ht_as_raise_slaving")
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: ["Anti-Slaver"]
        compiler.build_dialogue(accusation)
        manifest = meitou_target.convert([b], lw_marks=getattr(compiler, "lw_marks", []))
        records = {record["sid"]: record for record in b.records}
        root = next(record for record in b.records if record["name"] == accusation["id"])
        checks = {(records[sid]["int"]["condition name"], records[sid]["int"]["who"], value) for sid, value, *_ in root["ref"]["conditions"]}
        self.assertIn((manifest["carryingStranger"], 1, 1), checks)

    def test_a_squad_line_about_the_prisoner_also_checks_the_carried_person_is_a_stranger(self):
        pack = content.load_pack(Path(__file__).with_name("content") / "ashlands_lore.json")
        arrival = next(dialogue for dialogue in pack["dialogues"] if dialogue["id"] == "al_arrive_ashlands_carry")
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: []
        compiler.db = types.SimpleNamespace(recs={}, find=lambda *_: [{"sid": "zone-ash", "bool": {}}])
        compiler.build_dialogue(arrival)
        manifest = meitou_target.convert([b], lw_marks=getattr(compiler, "lw_marks", []))
        records = {record["sid"]: record for record in b.records}
        carried = [r for r in b.records if r["type"] == builder.T_LINE and
                   any(records[sid]["int"]["condition name"] == 46 for sid, *_ in r["ref"].get("conditions", []))]
        self.assertTrue(carried)
        for line in carried:
            checks = {(records[sid]["int"]["condition name"], records[sid]["int"]["who"], value) for sid, value, *_ in line["ref"]["conditions"]}
            self.assertIn((manifest["carryingStranger"], 0, 1), checks)


class LookoutCalls(unittest.TestCase):
    # #3031: Land Bats were called "Someone's coming, and they're not here to trade." People lines are for people; beasts get beast lines.
    def test_people_and_beasts_get_their_own_lines(self):
        pack = content.load_pack(Path(__file__).with_name("content") / "lookout.json")
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: ["player"]
        wanted = {"lk_generic": 0, "lk_beasts": 1}
        for dialogue in pack["dialogues"]:
            if dialogue["id"] in wanted:
                compiler.build_dialogue(dialogue)
        manifest = meitou_target.convert([b], lw_marks=getattr(compiler, "lw_marks", []))
        records = {record["sid"]: record for record in b.records}
        for name, animal in wanted.items():
            root = next(record for record in b.records if record["name"] == name)
            checks = {(records[sid]["int"]["condition name"], records[sid]["int"]["who"], value) for sid, value, *_ in root["ref"]["conditions"]}
            self.assertIn((manifest["animal"], 1, animal), checks, name)


class RaceKinds(unittest.TestCase):
    """The game takes a race limit as its whole race group: a drone said a Hive Prince's line on the test bench."""

    def build(self, **limits):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        return compiler.race_kinds(limits, "test"), compiler.errors

    def test_part_of_a_group_is_checked_exactly(self):
        self.assertEqual(self.build(races=["Hive Prince", "Hive Prince South Hive"], target_races=["Greenlander"])[0],
                         [{"race_kind": "prince", "who": "me"}, {"race_kind": "greenlander", "who": "target"}])

    def test_a_whole_group_needs_no_check(self):
        self.assertEqual(self.build(target_races=["Greenlander", "Scorchlander", "Shek"])[0], [])

    def test_part_of_a_group_beside_other_races_is_refused(self):
        self.assertTrue(self.build(target_races=["Scorchlander", "Shek"])[1])

    def test_a_princes_lines_carry_the_check(self):
        dissent = json.loads((Path(__file__).with_name("content") / "dissent.json").read_text(encoding="utf-8"))
        won = next(d for d in dissent["dialogues"] if d["id"] == "ds_prince_won")
        self.assertEqual(self.build(**{k: won[k] for k in ("races",)})[0], [{"race_kind": "prince", "who": "me"}])


class VictoryLines(unittest.TestCase):
    """"That one prayed. It didn't help." was said over beasts as well as people (found on the test bench)."""

    def checks(self, **extra):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: ["player"]
        compiler.build_dialogue({"id": "won", "event": "EV_I_DEFEATED_SQUAD", "packages": ["player:all"], "lines": [{"say": ["Down."]}], **extra})
        self.assertEqual(compiler.errors, [])
        records = {r["sid"]: r for r in b.records}
        root = next(r for r in b.records if r["name"] == "won")
        only_animals = builder.DC["DC_SQUAD_ONLY_ANIMALS"]
        return [value for sid, value, *_ in root["ref"].get("conditions", []) if records[sid]["int"]["condition name"] == only_animals], root["int"]["score bonus"]

    def test_a_victory_line_is_about_people(self):
        self.assertEqual(self.checks()[0], [0])
        self.assertEqual(self.checks()[1], self.checks(beasts=True)[1] - 1)     # the check adds a point: the line keeps its rank

    def test_a_line_that_fits_a_beast_too_is_left_alone(self):
        self.assertEqual(self.checks(beasts=True)[0], [])
        self.assertEqual(self.checks(**{"if": [{"cond": "DC_SQUAD_ONLY_ANIMALS", "who": "target", "value": 1}]})[0], [1])


class AlmsOffers(unittest.TestCase):
    def test_each_donation_quotes_the_cost_and_one_applicable_standing_outcome(self):
        pack = content.load_pack(Path(__file__).with_name("content") / "alms.json")
        self.assertEqual(6, len(pack["dialogues"]))   # three factions, two personalities each (play test 2026-12-04)
        for offer in pack["dialogues"]:
            with self.subTest(offer=offer["id"]):
                b = builder.ModBuilder("fixture")
                compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
                compiler.look = lambda _kind, name, _ctx: name
                compiler.packages_for = lambda *args: ["fixture package"]
                compiler.build_dialogue(offer)
                root = b.records[-1]
                manifest = meitou_target.convert([b], lw_effects=compiler.lw_effects)
                by_id = {record["sid"]: record for record in b.records}
                menu = by_id[root["ref"]["lines"][0][0]]
                *offers, decline = [by_id[sid] for sid, *_ in menu["ref"]["lines"]]
                self.assertFalse(decline["ref"].get("effects"))
                self.assertEqual(8, len(offers))
                for record, (cats, kind) in zip(offers, [(cats, kind) for cats in (100, 500) for kind in range(4)]):
                    ref = record["ref"]
                    self.assertNotIn(f"{cats} cats", record["str"]["text0"])  # the native effect supplies the price
                    label = (f"+{min(4, cats // 100)} standing", "to Friendly",
                             "Friendly cap reached", "no standing gain")[kind]
                    self.assertIn(label, record["str"]["text0"])
                    checks = {by_id[sid]["int"]["condition name"]: value for sid, value, *_ in ref["conditions"]}
                    self.assertEqual(cats - 1, checks[builder.DC["DC_PLAYERMONEY"]])
                    self.assertEqual(cats * 10 + kind, checks[manifest["favours"]["almsQuote"]])
                    effects = {by_id[sid]["int"]["action name"]: value for sid, value, *_ in ref["effects"]}
                    self.assertEqual({builder.DA["DA_TAKE_MONEY"]: cats, manifest["favours"]["alms"]: cats}, effects)


class GuildLicences(unittest.TestCase):
    def test_the_explanation_is_free_and_returns_to_the_original_choices(self):
        pack = content.load_pack(Path(__file__).with_name("content") / "x_guild.json")
        offers = [dialogue for dialogue in pack["dialogues"] if dialogue["id"].startswith("gl_licence_")]
        self.assertEqual(4, len(offers))
        for offer in offers:
            with self.subTest(offer=offer["id"]):
                b = builder.ModBuilder("fixture")
                compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
                compiler.look = lambda _kind, name, _ctx: name
                compiler.packages_for = lambda *args: ["fixture package"]
                compiler.build_dialogue(offer)
                root = b.records[-1]
                original_ids = [record["sid"] for record in b.records]
                compiler.add_dialogue_explanations()
                meitou_target.convert([b])
                by_id = {record["sid"]: record for record in b.records}
                menu = by_id[root["ref"]["lines"][0][0]]
                *choices, (question_id, chance, _, _) = menu["ref"]["lines"]
                self.assertEqual(3, len(choices))
                self.assertEqual(0, chance)
                question = by_id[question_id]
                if offer["id"] == "gl_licence_mercenary_guild":
                    self.assertIn("What's the book?", question["str"].values())
                explanation = by_id[question["ref"]["lines"][0][0]]
                self.assertEqual(choices, explanation["ref"]["lines"])
                self.assertFalse(question["ref"].get("effects"))
                self.assertFalse(explanation["ref"].get("effects"))
                purchase = by_id[choices[0][0]]
                self.assertIn("Pay 800 cats (+10 relations).", purchase["str"].values())
                paid = by_id[purchase["ref"]["lines"][0][0]]
                effects = {by_id[action]["int"]["action name"]: amount for action, amount, *_ in paid["ref"]["effects"]}
                self.assertEqual(800, effects[builder.DA["DA_TAKE_MONEY"]])
                self.assertEqual(1, effects[builder.DA["DA_INCREASE_FACTION_RANK"]])
                self.assertEqual(10, effects[builder.DA["DA_AFFECT_RELATIONS"]])
                self.assertEqual(original_ids, [record["sid"] for record in b.records[:len(original_ids)]])


class DefeatDialogue(unittest.TestCase):
    def test_only_twr_defeat_barks_without_gameplay_effects_get_the_victory_gate(self):
        b = builder.ModBuilder("fixture")
        victory = b.dialogue("victory", [(b.line(["We held."]), 0)])
        story_line = b.line(["I have something to tell you."], refs={"set variable": [(b.variable("story", 0), 1)]})
        story = b.dialogue("recruit_story", [(story_line, 0)])
        greet = b.dialogue("other_bark", [(b.line(["Evening."]), 0)])
        b.attach("fixture", victory, "EV_I_DEFEATED_SQUAD")
        b.attach("fixture", story, "EV_I_DEFEATED_SQUAD")
        b.attach("fixture", greet, "EV_I_SEE_NEUTRAL_SQUAD")
        base = builder.ModBuilder("base")
        base_root = base.dialogue("vanilla_defeat", [(base.line(["Stop."]), 0)])
        manifest = meitou_target.convert([b], base_records={r["sid"]: r for r in base.records})
        by_id = {r["sid"]: r for r in b.records}
        gate = manifest["talk"]["victory"]

        def conditions(dialogue):
            return [by_id[sid]["int"] for sid, *_ in by_id[dialogue]["ref"].get("conditions", [])]

        matched = [condition for condition in conditions(victory) if condition["condition name"] == gate]
        self.assertEqual([1], [condition["who"] for condition in matched])
        for root in (story, greet):
            self.assertNotIn(gate, [condition["condition name"] for condition in conditions(root)])
        self.assertFalse(next(r for r in base.records if r["sid"] == base_root)["ref"].get("conditions"))


class BaseVisitDialogue(unittest.TestCase):
    def test_visitors_use_local_town_levels_with_an_outpost_and_town_band(self):
        pack = content.load_pack(Path(__file__).with_name("content") / "x_native.json")
        roots = [dialogue for dialogue in pack["dialogues"]
                 if dialogue["id"].startswith(("nv_base_small_", "nv_base_town_", "nv_base_city_"))]
        self.assertEqual(24, len(roots))
        prefixes = ("nv_base_small_", "nv_base_town_", "nv_base_city_")
        conditions = {
            "nv_base_small_": [("<", 2)],
            "nv_base_town_": [(">", 1), ("<", 3)],
            "nv_base_city_": [(">", 2)],
        }
        for root in roots:
            with self.subTest(dialogue=root["id"]):
                b = builder.ModBuilder("fixture")
                compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
                compiler.look = lambda _kind, name, _ctx: name
                compiler.packages_for = lambda *_: ["fixture package"]
                compiler.build_dialogue(root)
                by_id = {record["sid"]: record for record in b.records}
                dialogue = next(record for record in b.records if record["name"] == root["id"])
                compiled = [(by_id[sid]["int"], value) for sid, value, *_ in dialogue["ref"]["conditions"]]
                self.assertNotIn(builder.DC["DC_PLAYERS_BEST_TOWN_LEVEL"],
                                 [condition["condition name"] for condition, _ in compiled])
                prefix = next(prefix for prefix in prefixes if root["id"].startswith(prefix))
                self.assertEqual([(builder.CE[content.CMP[compare]], value) for compare, value in conditions[prefix]],
                                 [(condition["compare by"], value) for condition, value in compiled
                                  if condition["condition name"] == builder.DC["DC_TOWN_LEVEL_CURRENT_LOCATION"]])



class ZoneDialogueScores(unittest.TestCase):
    """Arrival banter runs the best-scoring dialogue (Meitou #2028): a scored zone line that is certain, unlimited and unconditional would
    be said on every arrival there and drown out every other line."""

    def compile(self, **spec):
        b = builder.ModBuilder("fixture")
        zone = {"sid": "zone", "bool": {}}
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda kind, name: [zone] if kind == "zone" else []))
        compiler.build_dialogue(dict({"id": "fixture_arrive", "event": "EV_ENTER_BIOME", "zones": ["Zone"],
                                      "lines": [{"say": ["Dust again."]}]}, **spec))
        return compiler.errors

    def test_a_scored_certain_unlimited_unconditional_zone_line_is_refused(self):
        self.assertTrue(any("needs a chance below 100" in e for e in self.compile(score=3)))

    def test_any_limit_lets_it_through(self):
        for spec in ({"score": 3, "chance": 50}, {"score": 3, "repeat": 2},
                     {"score": 3, "if": [{"cond": "DC_STARVING", "who": "me", "value": 1}]}, {"score": 0}):
            with self.subTest(spec=spec):
                self.assertFalse([e for e in self.compile(**spec) if "needs a chance" in e])

class JobsManifest(unittest.TestCase):
    def test_older_job_rows_name_their_work_and_compile_the_finish_requirements(self):
        packs = ("dissent_errands", "hn_women", "quest_chains", "quest_chains_outlaws",
                 "quest_investigations", "recruits", "x_guild")
        for pack in packs:
            b = builder.ModBuilder("fixture")
            compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
            compiler.target = "meitou"
            compiler.look = lambda _kind, name, _ctx: name
            compiler.state_sid = lambda name, _ctx: name
            compiler.packages_for = lambda *_: ["fixture package"]
            compiler.not_trade = lambda packages: packages
            for quest in content.load_pack(Path(__file__).with_name("content") / (pack + ".json"))["quests"]:
                with self.subTest(quest=quest["id"]):
                    compiler.make_quest(quest)
                    detail = compiler.job_details["Quest " + quest["id"]]
                    self.assertTrue(detail["title"])
                    self.assertTrue(detail["payers"])
                    self.assertEqual(len(quest.get("steps", [])), len(detail["steps"]))
                    self.assertTrue(all(step and all(step) for step in detail["steps"]))
                    self.assertEqual(quest["report"].get("state"), detail["reportState"])
                    authored = [*quest.get("steps", []), quest["report"]]
                    self.assertEqual([step.get("take_items", []) for step in authored],
                                     [[[need["item"], need["count"]] for need in step] for step in detail["requiredItems"]])

    def test_entrusted_cargo_uses_one_guarded_transaction_per_reply(self):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *_: ["fixture package"]
        compiler.not_trade = lambda packages: packages
        pack = content.load_pack(Path(__file__).with_name("content") / "zzz_entrusted_cargo.json")
        quest, = pack["consignments"]
        compiler.make_consignment(quest)
        result = meitou_target.convert([b], lw_effects=compiler.lw_effects, lw_marks=compiler.lw_marks,
                                       job_details=compiler.job_details)
        job = result["jobDetails"]["Quest " + quest["id"]]
        code = job["cargo"]["code"]
        self.assertEqual(2000, job["cargo"]["reimbursement"])
        self.assertEqual(["Tech Hunters"], job["payers"])
        by_id = {r["sid"]: r for r in b.records}
        for op, label in enumerate(("offer", "deliver", "return", "repay"), 1):
            root = next(r for r in b.records if r["name"] == quest["id"] + "_" + label)
            self.assertIn((code, op), [(by_id[sid]["int"]["condition name"], value)
                                       for sid, value, *_ in root["ref"]["conditions"]])
            reply = next(r for r in b.records if quest[label]["reply"] in r["str"].values())
            self.assertEqual([(code, op)], [(by_id[sid]["int"]["action name"], value)
                                            for sid, value, *_ in reply["ref"]["effects"]])

    def test_note_keeps_its_destination_and_can_be_reissued_when_absent(self):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: ["fixture package"]
        compiler.not_trade = lambda packages: packages
        pack = content.load_pack(Path(__file__).with_name("content") / "x_courier.json")
        quest = next(job for job in pack["quests"] if job["id"] == "cr_note")
        compiler.make_quest(quest)
        manifest = meitou_target.convert([b], lw_marks=compiler.lw_marks, lw_effects=compiler.lw_effects,
                                        job_details=compiler.job_details)
        detail = manifest["jobDetails"]["Quest cr_note"]
        self.assertEqual([["Mongrel"]], detail["steps"])
        self.assertTrue(detail["replacement"])
        item_code = next(item["code"] for item in manifest["squadItems"] if item["item"] == "Sealed Note")
        records = {record["sid"]: record for record in b.records}
        again = next(record for record in b.records if record["name"] == "cr_note_again")
        self.assertIn((item_code, 0), [(records[sid]["int"]["condition name"], value)
                                       for sid, value, *_ in again["ref"]["conditions"]])


class ContractOffers(unittest.TestCase):
    def test_paladin_checks_the_traveller_before_any_contract_reply(self):
        for faction in ("The Holy Nation", "Holy Nation Outlaws", "United Cities"):
            b = builder.ModBuilder("fixture")
            compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
            compiler.target = "meitou"
            compiler.look = lambda _kind, name, _ctx: name
            compiler.packages_for = lambda *args: ["guards"]
            compiler.not_trade = lambda packages: packages
            compiler.states["Test killed by player"] = "dead"
            compiler.make_contract({"id": "test", "state": "Test killed by player", "trust_rank": 2,
                                    "factions": [faction], "offer": ["o"], "accept": ["a"], "accepted": ["d"],
                                    "decline": ["n"], "report": ["r"]})
            records = {r["sid"]: r for r in b.records}
            for r in b.records:
                if r["type"] != builder.T_DIALOGUE:
                    continue
                checks = [(records[sid]["int"]["who"], value) for sid, value, *_ in r["ref"].get("conditions", [])
                          if records[sid]["int"]["condition name"] == builder.DC["DC_IS_SAME_RACE_AS_ME"]]
                expected = faction == "The Holy Nation" and r["name"] == "test - offer"
                self.assertEqual([(1, 1)] if expected else [], checks, r["name"])

    def test_successor_uses_its_own_handin_record_without_a_combat_gate(self):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.states["Successor killed by player"] = "successor-state"
        compiler.camps = [{"name": "Outlaw", "character": "outlaw", "successor": {"name": "Successor", "character": "heir"}}]
        spec = {"outlaws": [{"name": "Outlaw", "successor": {"name": "Successor"}}],
                "contracts": [{"id": "outlaw_contract", "state": "Outlaw killed by player", "reward": 9500, "trust_rank": 2}]}
        contract, = content.successor_contracts(spec)
        compiler.make_contract(contract)
        self.assertEqual(0, contract["trust_rank"])
        self.assertEqual(2, sum(key == "contracttarget:heir" for _, key, *_ in compiler.lw_marks))
        self.assertEqual("heir", compiler.job_details[f"Contract {contract['id']}"]["targetRecord"])
        self.assertFalse(any(key == "contractoffer" for _, key, *_ in compiler.lw_marks))

    def test_kill_jobs_ask_that_the_target_is_not_dead_already(self):
        # SWEEP.md F1: "X killed by player" stays false when someone else killed X, so the job on X was offered for good.
        # SWEEP.md F32: a quest that ends with an outlaw names them for "Find contract targets", as a contract does.
        for already in (False, True):                       # with and without a state of the game's own to use
            b = builder.ModBuilder("fixture")
            char = {"sid": "outlaw", "type": T["character"], "name": "Outlaw", "ref": {}, "bool": {"unique": 1}}
            recs = {"outlaw": char}
            if already:
                recs["gone"] = {"sid": "gone", "type": T["world_state"], "name": "outlaw gone", "bool": {}, "ref": {"NPC is": [("outlaw", 0, 0, 0)]}}
            compiler = content.Compiler(b, types.SimpleNamespace(recs=recs, find=lambda kind, name: [char] if name == "Outlaw" else []))
            compiler.target = "meitou"
            compiler.make_state({"name": "Outlaw killed by player", "npc": "Outlaw", "is": "dead"})
            compiler.packages_for = lambda *args, **kw: ["guards"]
            compiler.make_contract({"id": "outlaw_contract", "state": "Outlaw killed by player", "reward": 3000,
                                    "offer": ["Kill them for 3000 cats."], "accept": ["Yes."], "accepted": ["Good."], "report": ["Paid."]})
            compiler.make_quest({"id": "outlaw_quest", "offer": {"say": ["Find them for 1000 cats."], "accept": ["Yes."], "accepted": ["Good."]},
                                 "steps": [], "report": {"say": ["Paid."], "state": "Outlaw killed by player", "reward": 1000}})
            records = {r["sid"]: r for r in b.records}
            offers = [r for r in b.records if r["type"] == builder.T_DIALOGUE and r["name"].endswith("offer")]
            self.assertEqual(2, len(offers))
            for offer in offers:
                asked = [(recs.get(sid) or records[sid], value) for sid, value, *_ in offer["ref"]["world state"]]
                self.assertIn((False, 0), [(bool(s["bool"].get("player involvement")), v) for s, v in asked], offer["name"])
                self.assertIn((True, 0), [(bool(s["bool"].get("player involvement")), v) for s, v in asked], offer["name"])
            self.assertEqual(not already, "Outlaw is dead" in compiler.states)
            self.assertEqual("outlaw", compiler.job_details["Quest outlaw_quest"]["targetRecord"])
            self.assertFalse(compiler.errors)

    def test_contract_on_a_named_character_without_a_camp_checks_the_carried_body(self):
        # The cannibal leaders have no roaming camp; their hand-ins took any carried bounty and closed the contract (1.35 sweep).
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: ["fixture package"]
        compiler.not_trade = lambda packages: packages
        compiler.states["Alder Quill killed by player"] = "quill-state"
        compiler.created[("character", "Alder Quill")] = "quill"
        compiler.make_contract({"id": "cn_alder_quill_contract", "state": "Alder Quill killed by player", "reward": 6000,
                                "factions": ["The Holy Nation"], "offer": ["o"], "accept": ["a"], "accepted": ["d"],
                                "decline": ["n"], "report": ["r"]})
        self.assertEqual(2, sum(key == "contracttarget:quill" for _, key, *_ in compiler.lw_marks))

    def test_authored_trust_and_giver_are_independent_of_reward(self):
        b = builder.ModBuilder("fixture")
        faction = builder._rec(T["faction"], "payer", "Payer")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda kind, name: [faction] if name == "Payer" else []))
        compiler.target = "meitou"
        compiler.states["Test outlaw killed by player"] = "test-state"
        compiler.camps = [{"name": "Test outlaw", "character": "test-outlaw"}]
        compiler.make_contract({"id": "test-contract", "state": "Test outlaw killed by player", "reward": 6600,
                                "difficulty": "regular", "trust_rank": 0, "factions": ["Payer"],
                                "offer": ["There is a job."], "accept": ["I'll take it."],
                                "accepted": ["Good."], "report": ["Here is your pay."]})
        report = next(r for r in b.records if r["name"] == "test-contract - report")
        self.assertEqual([("payer", 1, 0, 0)], report["ref"].get("my faction"))
        self.assertFalse(any(r["int"].get("condition name") == builder.DC["DC_FACTION_RANK"] for r in b.records))

    def test_difficulty_only_gates_the_offer_and_both_handins_require_the_named_target(self):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.states["Test outlaw killed by player"] = "test-state"
        compiler.camps = [{"name": "Test outlaw", "character": "test-outlaw"}]
        compiler.make_contract({"id": "test-contract", "state": "Test outlaw killed by player", "reward": 500,
                                "difficulty": "starter", "offer": ["There is a job."], "accept": ["I'll take it."],
                                "accepted": ["Good."], "report": ["Here is your pay."]})
        manifest = meitou_target.convert([b], lw_marks=compiler.lw_marks, lw_effects=compiler.lw_effects)
        records = {r["sid"]: r for r in b.records}
        roots = {r["name"].split(" - ")[1]: r for r in b.records if r["name"].startswith("test-contract - ")}
        offers = manifest.get("contractOffers", {})
        self.assertEqual(["test-outlaw"], offers.get("targets"))
        for name, root in roots.items():
            conditions = [records[sid]["int"] for sid, *_ in root["ref"].get("conditions", [])]
            codes = [condition["condition name"] for condition in conditions]
            self.assertEqual(name == "offer", offers["offer"] in codes)
            self.assertEqual(name.startswith("handin"), offers["handin"] in codes)
            for condition in conditions:
                if condition["condition name"] in (offers["offer"], offers["handin"]):
                    self.assertEqual(1, condition["who"])
            if name == "report" or name.startswith("handin"):
                line = records[root["ref"]["lines"][0][0]]
                actions = [records[sid]["int"]["action name"] for sid, *_ in line["ref"]["effects"]]
                self.assertIn(builder.DA["DA_INCREASE_FACTION_RANK"], actions)
        line = records[roots["offer"]["ref"]["lines"][0][0]]
        self.assertTrue(any("small gang" in text for text in line["str"].values()))


class RumourDelivery(unittest.TestCase):
    def test_lore_bar_rumours_use_their_topics_without_gating_other_events(self):
        b = builder.ModBuilder("fixture")
        cases = [
            ("al_rum_famine_local", "EV_BAR_TALK", "civic", 2),
            ("sb_rum_tanner_near", "EV_BAR_TALK", "road", 1),
            ("hz_far_tradersguild_north", "EV_BAR_TALK", "code", 1),
            ("cn_gw_r_neigh", "EV_BAR_TALK", "code", 1),
            ("cn_wh_r_trust", "EV_BAR_TALK", None, None),
            ("hz_can_camp_ritual", "EV_BAR_TALK", None, None),
            ("al_rum_prompted", "EV_PLAYER_TALK_TO_ME", None, None),
            ("sb_rum_threat", "EV_I_SEE_ENEMY_PLAYER", None, None),
            ("sb_v_banter", "EV_BAR_TALK", None, None),
            ("qc_tipoff_rum_as", "EV_BAR_TALK", None, None),
        ]
        roots = {}
        for name, event, _, _ in cases:
            line = b.line("There was talk of it.")
            root = b.dialogue(name, [(line, 0)], chance=15)
            b.attach("npc-pack", root, event)
            roots[name] = (root, line)

        gossip = meitou_target.convert([b])["gossip"]
        records = {r["sid"]: r for r in b.records}
        for name, _, gate, topic in cases:
            with self.subTest(name=name):
                root, line = roots[name]
                codes = [records[target]["int"]["condition name"]
                         for target, *_ in records[root]["ref"].get("conditions", [])]
                effects = [(records[target]["int"]["action name"], value)
                           for target, value, *_ in records[line]["ref"].get("effects", [])
                           if records[target]["int"]["action name"] != meitou_target.SAID_CODE]   # 2.81's log marker on Talk To openers
                self.assertEqual([gossip[gate]] if gate else [],
                                 [code for code in codes if code in (gossip["road"], gossip["civic"], gossip["code"])])
                self.assertEqual([(gossip["delivery"], topic)] if gate else [], effects)
                self.assertEqual(15, records[root]["float"]["chance temporary"])

    def test_a_line_shared_by_every_offer_is_logged_once(self):
        """Review 2026-12-31: one "we don't hire your kind" was in the log as 57 conversations."""
        b = builder.ModBuilder("fixture")
        shared, own = b.line("We don't hire your kind."), b.line("There's work, if you want it.")
        for name, lines in (("offer_a", [(own, 0), (shared, 0)]), ("offer_b", [(shared, 0)])):
            b.attach("npc-pack", b.dialogue(name, lines, chance=15), "EV_PLAYER_TALK_TO_ME")
        table = meitou_target.convert([b])["said"]
        records = {r["sid"]: r for r in b.records}
        marks = lambda sid: [value for target, value, *_ in records[sid]["ref"].get("effects", [])
                             if records[target]["int"]["action name"] == table["code"]]
        self.assertEqual(["shared by several talks"], [table["roots"][i] for i in marks(shared)])
        self.assertEqual(["offer_a"], [table["roots"][i] for i in marks(own)])

    def test_named_outlaw_bar_rumours_share_the_road_quota(self):
        b = builder.ModBuilder("fixture")
        bar = "EV_BAR_TALK"
        roots = {}
        for suffix, event in (("rum_local", bar), ("rum_near", bar), ("rum_far", bar),
                              ("killed", bar), ("imprisoned", bar), ("taunt", "EV_I_SEE_ENEMY_PLAYER"),
                              ("won", "EV_I_DEFEATED_SQUAD"), ("other", bar)):
            line = b.line("An outlaw was here.")
            root = b.dialogue(f"ol_orsa_quillon_{suffix}", [(line, 0)], chance=12)
            b.attach("npc-pack", root, event)
            roots[suffix] = (root, line)

        gossip = meitou_target.convert([b])["gossip"]
        records = {r["sid"]: r for r in b.records}
        rumours = {"rum_local", "rum_near", "rum_far", "killed", "imprisoned"}
        for suffix, (root, line) in roots.items():
            with self.subTest(suffix=suffix):
                codes = [records[target]["int"]["condition name"]
                         for target, *_ in records[root]["ref"].get("conditions", [])]
                effects = [(records[target]["int"]["action name"], value)
                           for target, value, *_ in records[line]["ref"].get("effects", [])]
                self.assertEqual(suffix in rumours, gossip["road"] in codes)
                self.assertEqual([(gossip["delivery"], 1)] if suffix in rumours else [], effects)
                self.assertEqual(12, records[root]["float"]["chance temporary"])

    def test_spoken_lines_share_the_quota_path_and_ordinary_dialogue_stays_out(self):
        b = builder.ModBuilder("fixture")
        threat = b.line("The road's bad.")
        remark = b.line("The road's bad.")
        readout = b.line("Hear the news!")
        civic = b.line("The trader has news.")
        taunt = b.line("The road's bad.")
        records = {name: b.dialogue(name, [(sid, 0)], chance=20)
                   for name, sid in (("rv_0_sight", threat), ("banter", remark),
                                     ("rm_news_cry", readout), ("rm_news", civic), ("on_quillon_ataunt", taunt))}
        b.attach("npc-pack", records["on_quillon_ataunt"], "EV_I_SEE_ENEMY_PLAYER")
        manifest = meitou_target.convert([b])
        gossip = manifest["gossip"]
        self.assertTrue(gossip["writtenChance"])
        by_id = {r["sid"]: r for r in b.records}
        effects = lambda sid: [by_id[target]["int"]["action name"] for target, *_ in by_id[sid]["ref"].get("effects", [])]
        codes = lambda name: [by_id[target]["int"]["condition name"]
                              for target, *_ in by_id[records[name]]["ref"].get("conditions", [])]
        self.assertEqual([gossip["delivery"]], effects(threat))
        self.assertEqual([gossip["delivery"]], effects(civic))
        self.assertEqual([], effects(remark))
        self.assertEqual([], effects(readout))
        self.assertEqual([], effects(taunt))
        self.assertEqual([gossip["rival"]], codes("rv_0_sight"))
        self.assertEqual([gossip["civic"]], codes("rm_news"))
        self.assertEqual([gossip["uncounted"]], codes("rm_news_cry"))
        self.assertIn(gossip["uncounted"], codes("on_quillon_ataunt"))
        self.assertEqual([], codes("banter"))
        self.assertEqual(20, by_id[records["rm_news"]]["float"]["chance temporary"])


class TalkBusinessPriority(unittest.TestCase):
    def test_paladin_challenge_yields_only_when_open_without_raising_offer_priority(self):
        talk = builder.EV["EV_PLAYER_TALK_TO_ME"]
        challenge = "19085-Dialogue.mod"
        data = {"guards": {"type": T["package"], "name": "patrol", "ref": {"dialogs": [(challenge, talk, 0, 0)]}},
                challenge: {"sid": challenge, "type": builder.T_DIALOGUE, "name": "challenge", "bool": {"locked": 1}, "ref": {}}}
        b = builder.ModBuilder("fixture")
        offer = b.dialogue("offer", [(b.line("Work?"), 0)], score_bonus=4)
        b.attach("guards", offer, talk)
        manifest = meitou_target.convert([b], base_records=data)
        self.assertEqual([challenge], manifest["business"]["roots"])
        records = {r["sid"]: r for r in b.records}
        self.assertEqual(3, records[offer]["int"]["score bonus"])
        self.assertIn((meitou_target.BUSINESS_OPEN_CODE, 0), [
            (records[sid]["int"]["condition name"], value) for sid, value, *_ in records[offer]["ref"]["conditions"]])

    def test_protected_menus_keep_active_cargo_and_label_suppressed_offers(self):
        base = builder.ModBuilder("base")
        b = builder.ModBuilder("fixture")
        talk = builder.EV["EV_PLAYER_TALK_TO_ME"]
        trade = base.dialogue("trade", [(base.line("Trade?", effects=[("DA_TRADE", 0)]), 0)])
        base.attach("shop", trade, talk)
        roots = [b.dialogue(label, [(b.line(label), 0)]) for label in ("offer", "deliver", "return", "repay")]
        for sid in roots:
            b.attach("shop", sid, talk)
        manifest = meitou_target.convert(
            [b], base_records={r["sid"]: r for r in base.parsed()["records"]},
            lw_marks=[(sid, "cargo:Quest fixture", 1, 0, i) for i, sid in enumerate(roots, 1)],
            job_details={"Quest fixture": {"cargo": {"item": "gauges"}}})

        self.assertEqual([(sid, talk) for sid in roots[1:]], b._package_adds.get("shop", []))
        self.assertEqual(roots[:1], manifest["protectedTalkRoots"])

    def test_business_on_the_same_character_protects_sibling_and_inherited_packages(self):
        base = builder.ModBuilder("base")
        b = builder.ModBuilder("fixture")
        talk = builder.EV["EV_PLAYER_TALK_TO_ME"]
        bounty = base.line("Give the prisoner to me.", effects=[("DA_PAY_BOUNTY", 0)])
        handin = base.dialogue("bounty hand-in", [(bounty, 0)])
        base.attach("bounty desk", handin, talk)
        data = {r["sid"]: r for r in base.parsed()["records"]}
        for name in ("generic parent", "generic child", "second desk", "ordinary package"):
            data[name] = builder._rec(builder.T_PACKAGE, name, name)
        data["generic child"]["ref"]["inheritsFrom"] = [("generic parent", 0, 0, 0)]
        officer = builder._rec(T["character"], "officer", "Officer")
        officer["ref"]["dialogue package"] = [("generic child", 0, 0, 0), ("bounty desk", 0, 0, 0)]
        data[officer["sid"]] = officer
        captain = builder._rec(T["character"], "captain", "Captain")
        captain["ref"]["dialogue package"] = [("second desk", 0, 0, 0)]
        captain["ref"]["dialogue"] = [(handin, 0, 0, 0)]
        data[captain["sid"]] = captain

        offer = b.dialogue("casual offer", [(b.line("Hear me out."), 0)])
        for package in ("generic parent", "generic child", "second desk", "ordinary package"):
            b.attach(package, offer, talk)

        meitou_target.convert([b], base_records=data)

        self.assertEqual({"ordinary package": [(offer, talk)]}, b._package_adds)

    def test_our_own_people_keep_their_hiring_talk_on_a_trading_package(self):
        # SWEEP.md F20: the twelve recruits speak from mercenary packages that hire and trade, so the build stripped "Join us"
        # off every one of them from 2026-12-02 on.
        base = builder.ModBuilder("base")
        b = builder.ModBuilder("fixture")
        talk = builder.EV["EV_PLAYER_TALK_TO_ME"]
        hire = base.dialogue("hire", [(base.line("Need a merc?", effects=[("DA_TAKE_MONEY", 2000)]), 0)])
        base.attach("mercenaries", hire, talk)
        b.add(builder._rec(T["character"], "our-recruit", "Our recruit"))
        join = [("DA_JOIN_SQUAD_FAST", 0)]
        ours = b.dialogue("recruit", [(b.line("Room for one more?", effects=join), 0)], refs={"is character": [("our-recruit", 1)]})
        theirs = b.dialogue("anyone", [(b.line("Room for one more?", effects=join), 0)])
        for sid in (ours, theirs):
            b.attach("mercenaries", sid, talk)
        manifest = meitou_target.convert([b], base_records={r["sid"]: r for r in base.parsed()["records"]})
        self.assertEqual([(ours, talk)], b._package_adds["mercenaries"])
        self.assertEqual(["anyone"], meitou_target.hiring_left_out([b], manifest["protectedTalkRoots"]))   # and the build fails on that

    def test_business_that_starts_locked_keeps_casual_talk_behind_a_gate(self):
        # 20261213cv play test: the gate guards' only business line is the drug-bust bribe, locked until a bust. Counting it as
        # business stripped every offer and quest line from the package, so no Samurai Gate Guard in Stoat would talk at all.
        base = builder.ModBuilder("base")
        b = builder.ModBuilder("fixture")
        talk = builder.EV["EV_PLAYER_TALK_TO_ME"]
        bribe_line = base.line("Paying my respects.", effects=[("DA_TAKE_MONEY", 2000)])
        bribe = base.dialogue("Drug bust bribe", [(bribe_line, 0)])
        base.attach("gate guards", bribe, talk)
        sale = base.dialogue("shop", [(base.line("Let's trade.", effects=[("DA_TRADE", 0)]), 0)])
        base.attach("shopkeepers", sale, talk)
        data = {r["sid"]: r for r in base.parsed()["records"]}
        data[bribe]["bool"]["locked"] = 1
        for name in ("gate guards", "shopkeepers"):
            data[name]["name"] = name

        offer = b.dialogue("casual offer", [(b.line("There's a price on a man."), 0)])
        for package in ("gate guards", "shopkeepers"):
            b.attach(package, offer, talk)

        manifest = meitou_target.convert([b], base_records=data)

        self.assertEqual({"gate guards": [(offer, talk)]}, b._package_adds)
        self.assertEqual({"code": meitou_target.BUSINESS_OPEN_CODE, "roots": [bribe]}, manifest["business"])
        records = {r["sid"]: r for r in b.records}
        gates = [c for c, *_ in records[offer]["ref"]["conditions"]
                 if records[c]["int"].get("condition name") == meitou_target.BUSINESS_OPEN_CODE]
        self.assertEqual(1, len(gates))
        self.assertIn((gates[0], 0, 0, 0), records[offer]["ref"]["conditions"])

    def test_a_job_offer_on_a_package_shared_with_traders_waits_only_for_the_traders(self):
        # Roadmap 2.139 (Sonsee's report): an offer on a package that a trader also carries was stripped from everyone who carries it,
        # leaving 20 jobs and 12 contracts with nobody to offer them. It stays, behind a gate for speakers whose record does business.
        base = builder.ModBuilder("base")
        b = builder.ModBuilder("fixture")
        talk = builder.EV["EV_PLAYER_TALK_TO_ME"]
        sale = base.dialogue("shop", [(base.line("Let's trade.", effects=[("DA_TRADE", 0)]), 0)])
        base.attach("trader desk", sale, talk)
        data = {r["sid"]: r for r in base.parsed()["records"]}
        data["swampers"] = builder._rec(builder.T_PACKAGE, "swampers", "swampers")
        trader = builder._rec(T["character"], "trader", "Swamp Trader")
        trader["ref"]["dialogue package"] = [("swampers", 0, 0, 0), ("trader desk", 0, 0, 0)]
        villager = builder._rec(T["character"], "villager", "Swamper")
        villager["ref"]["dialogue package"] = [("swampers", 0, 0, 0)]
        data.update({c["sid"]: c for c in (trader, villager)})

        offer = b.dialogue("q_hemp_offer", [(b.line("Got work, if you'll take it."), 0)])
        casual = b.dialogue("casual talk", [(b.line("Wet one today."), 0)])
        for package in ("swampers", "trader desk"):
            b.attach(package, offer, talk)
        b.attach("swampers", casual, talk)
        score = {r["sid"]: r for r in b.records}[offer]["int"].get("score bonus", 0)

        manifest = meitou_target.convert([b], base_records=data)

        self.assertEqual({"swampers": [(offer, talk)]}, b._package_adds)   # not on the trader's own desk, nor the casual line
        self.assertEqual(meitou_target.BUSINESS_SPEAKER_CODE, manifest["business"]["speakerCode"])
        self.assertEqual(["trader"], manifest["business"]["speakers"])
        records = {r["sid"]: r for r in b.records}
        gates = [c for c, *_ in records[offer]["ref"]["conditions"]
                 if records[c]["int"].get("condition name") == meitou_target.BUSINESS_SPEAKER_CODE]
        self.assertEqual(1, len(gates))
        self.assertEqual(0, records[gates[0]]["int"]["compare by"])
        self.assertEqual(score - 1, records[offer]["int"]["score bonus"])   # the gate's own point cancelled

    def test_a_death_meitou_keeps_no_state_for_asks_the_squads_own_record(self):
        # A player's log (2026-12-21): the Fog Prince isn't unique, so "Fog Prince killed by player" never turned true and iq_fog never paid.
        b = builder.ModBuilder("fixture")
        data = {}
        for sid, name, unique in (("prince", "Fog Prince", 0), ("king", "Dust King", 1)):
            data[sid] = builder._rec(T["character"], sid, name)
            data[sid]["bool"]["unique"] = unique
            state = builder._rec(T["world_state"], sid + "-dead", name + " killed by player")
            state["ref"]["NPC is"] = [(sid, 0, 0, 0)]
            b.add(state)
        made = {}
        for name, state, wanted in (("report", "prince-dead", 1), ("alive", "prince-dead", 0), ("other", "king-dead", 1)):
            made[name] = b.dialogue(name, [(b.line("Well?"), 0)], refs={"world state": [(state, wanted)]})
        before = {r["sid"]: r["int"].get("score bonus", 0) for r in b.records}

        manifest = meitou_target.convert([b], base_records=data, job_details={
            "Quest fog": {"reportStateId": "prince-dead"}, "Quest dust": {"reportStateId": "king-dead"}})

        records = {r["sid"]: r for r in b.records}
        code = manifest["namedKills"][0]["killed"]
        self.assertEqual(["Fog Prince"], [n["name"] for n in manifest["namedKills"]])
        for name, wanted in (("report", 1), ("alive", 0)):
            root = records[made[name]]
            self.assertNotIn("world state", root["ref"])
            self.assertEqual([(code, wanted)], [(records[c]["int"]["condition name"], v) for c, v, *_ in root["ref"]["conditions"]])
            self.assertEqual(before[made[name]] + 1, root["int"]["score bonus"])      # scores as the world state did
        self.assertEqual([("king-dead", 1)], [e[:2] for e in records[made["other"]]["ref"]["world state"]])
        self.assertEqual("Fog Prince", manifest["jobDetails"]["Quest fog"]["reportNamed"])
        self.assertNotIn("reportNamed", manifest["jobDetails"]["Quest dust"])

    def test_one_of_many_taken_alive_asks_for_the_squads_cage(self):
        # SWEEP.md: "Fog Prince imprisoned by player" could never turn true, so the job paid for a live one was never paid
        b = builder.ModBuilder("fixture")
        data = {}
        for sid, name, unique in (("prince", "Fog Prince", 0), ("king", "Dust King", 1)):
            data[sid] = builder._rec(T["character"], sid, name)
            data[sid]["bool"]["unique"] = unique
            state = builder._rec(T["world_state"], sid + "-held", name + " imprisoned by player")
            state["ref"]["NPC is"] = [(sid, 2, 0, 0)]
            b.add(state)
        made = {name: b.dialogue(name, [(b.line("Well?"), 0)], refs={"world state": [(state, 1)]})
                for name, state in (("report", "prince-held"), ("other", "king-held"))}
        manifest = meitou_target.convert([b], base_records=data, job_details={
            "Quest fog": {"reportHeldStateId": "prince-held"}, "Quest dust": {"reportHeldStateId": "king-held"}})
        records = {r["sid"]: r for r in b.records}
        code = manifest["namedHeld"][0]["code"]
        self.assertEqual(["Fog Prince"], [n["item"] for n in manifest["namedHeld"]])
        root = records[made["report"]]
        self.assertNotIn("world state", root["ref"])
        self.assertEqual([(code, 1)], [(records[c]["int"]["condition name"], v) for c, v, *_ in root["ref"]["conditions"]])
        self.assertEqual([("king-held", 1)], [e[:2] for e in records[made["other"]]["ref"]["world state"]])
        self.assertEqual("Fog Prince", manifest["jobDetails"]["Quest fog"]["reportHeldNamed"])
        self.assertNotIn("reportHeldNamed", manifest["jobDetails"]["Quest dust"])

    def test_talk_steps_aside_for_carried_people_and_imprisoned_speakers(self):
        b = builder.ModBuilder("fixture")
        off = b.line("Have you heard?")
        news = b.dialogue("news to a visitor", [(off, 0)])
        ambient = b.dialogue("news on the road", [(off, 0)])
        bounty = b.line("Set them down.", effects=[("DA_PAY_BOUNTY", 0)])
        handin = b.dialogue("bounty hand-in", [(bounty, 0)], conditions=[(b.condition("DC_CARRYING_BOUNTY_ALIVE", who=1), 1)])
        for sid in (news, handin):
            b.attach("guard-package", sid, "EV_PLAYER_TALK_TO_ME")
        b.attach("guard-package", ambient, "EV_I_SEE_NEUTRAL_SQUAD")

        meitou_target.convert([b])
        records = {r["sid"]: r for r in b.records}

        def guards(sid):
            return {(records[cond]["int"]["condition name"], records[cond]["int"]["who"], val)
                    for cond, val, *_ in records[sid]["ref"].get("conditions", [])}

        self.assertIn((14, 0, 0), guards(news))
        self.assertIn((56, 0, 0), guards(news))
        self.assertIn((56, 0, 0), guards(handin))
        self.assertIn((46, 1, 0), guards(news))
        self.assertNotIn((46, 1, 0), guards(ambient))
        self.assertIn((14, 0, 0), guards(handin))
        self.assertNotIn((46, 1, 0), guards(handin))

    def test_a_prisoners_own_lines_ask_for_the_cage(self):
        # SWEEP.md F21: every Talk To line was also given "I am not caged", so nobody in a cage ever said a word of ours.
        b = builder.ModBuilder("fixture")
        ruler = builder._rec(T["character"], "ruler", "Ruler")
        ruler["bool"]["unique"] = 1                     # as every ruler is: Meitou keeps states for nobody else
        b.add(ruler)
        for sid, name, state in (("taken", "Ruler imprisoned by player", 2), ("dead", "Ruler killed by player", 0)):
            record = builder._rec(T["world_state"], sid, name)
            record["ref"]["NPC is"] = [("ruler", state, 0, 0)]
            b.add(record)
        line = b.line("Let me out.")
        anyone = b.dialogue("a prisoner", [(line, 0)], conditions=[(b.condition("DC_IS_IMPRISONED"), 1)])
        named = b.dialogue("the ruler, taken", [(line, 0)], refs={"is character": [("ruler", 1)], "world state": [("taken", 1)]})
        news = b.dialogue("talk of the ruler", [(line, 0)], refs={"world state": [("taken", 1)]})
        ghost = b.dialogue("the ruler, dead", [(line, 0)], refs={"is character": [("ruler", 1)], "world state": [("dead", 1)]})
        for sid in (anyone, named, news, ghost):
            b.attach("guard-package", sid, "EV_PLAYER_TALK_TO_ME")
        meitou_target.convert([b])
        records = {r["sid"]: r for r in b.records}

        def caged(sid):
            return [val for cond, val, *_ in records[sid]["ref"]["conditions"]
                    if records[cond]["int"]["condition name"] == 14 and records[cond]["int"]["who"] == 0]

        self.assertEqual([[1], [1], [0], [0]], [caged(s) for s in (anyone, named, news, ghost)])


    def test_existing_trade_recruitment_and_paid_quest_packages_keep_their_talk_menu(self):
        base = builder.ModBuilder("vanilla")
        b = builder.ModBuilder("fixture")
        talk = builder.EV["EV_PLAYER_TALK_TO_ME"]
        additions = b.dialogue("new track offer", [(b.line("Hear me out."), 0)])
        for action in ("DA_TRADE", "DA_JOIN_SQUAD_FAST", "DA_GIVE_MONEY"):
            root = base.dialogue(action, [(base.line("Existing business.", effects=[(action, 0)]), 0)])
            base.attach(action, root, talk)
            b.attach(action, additions, talk)
            b.attach(action, additions, "EV_I_SEE_NEUTRAL_SQUAD")
        b.attach("ordinary npc", additions, talk)
        b.attach("child package", additions, talk)
        var = b.variable("an active quest")
        report = b.dialogue("return for payment", [(b.line("Here is your pay."), 0)], refs={"variable equals": [(var, 1)]})
        b.attach("DA_GIVE_MONEY", report, talk)
        data = {r["sid"]: r for r in base.parsed()["records"]}
        root, *_ = data["DA_TRADE"]["ref"]["dialogs"][0]
        data["DA_TRADE"]["ref"]["dialogs"] = [(root, 0, talk, 0)]
        data["child package"] = {"ref": {"inheritsFrom": [("DA_TRADE", 0, 0, 0)]}}

        manifest = meitou_target.convert([b], base_records=data)

        self.assertEqual(4, manifest["stats"]["talk_business_packages"])
        self.assertEqual(4, manifest["stats"]["talk_business_attachments_skipped"])
        ambient = (additions, builder.EV["EV_I_SEE_NEUTRAL_SQUAD"])
        for action in ("DA_TRADE", "DA_JOIN_SQUAD_FAST"):
            self.assertEqual([ambient], b._package_adds[action])
        self.assertEqual([ambient, (report, talk)], b._package_adds["DA_GIVE_MONEY"])
        self.assertEqual([(additions, talk)], b._package_adds["ordinary npc"])
        self.assertNotIn("child package", b._package_adds)


class CompanionTitles(unittest.TestCase):
    def test_optional_titles_compile_without_companion_records_and_keep_their_gate(self):
        compiler = content.Compiler(builder.ModBuilder("fixture"), types.SimpleNamespace(recs={}, find=lambda *_: []))
        title = {"id": "baddebt", "name": "the Bad Debt", "scope": "member", "stat": "kills",
                 "faction": "Debt Collectors", "at": 5, "required_record": "fixture-rent.mod"}
        compiler.compile({"titles": [title]})

        self.assertEqual([], compiler.errors)
        manifest = meitou_target.convert([compiler.b], titles=compiler.titles)
        self.assertEqual("fixture-rent.mod", manifest["notoriety"]["titles"][0]["requiredRecord"])


class TownRecordIds(unittest.TestCase):
    def test_base_town_record_ids_are_kept_by_canonical_name(self):
        base = {
            "50522-rebirth.mod": {"type": T["town"], "name": "Cannibal Capital"},
            "14539-gamedata.base": {"type": T["town"], "name": "Skinhouse HQ"},
            "not-a-town": {"type": T["character"], "name": "Cannibal Capital"},
        }
        self.assertEqual(
            {"Cannibal Capital": ["50522-rebirth.mod"], "Skinhouse HQ": ["14539-gamedata.base"]},
            meitou_target._town_record_ids(["Cannibal Capital", "Skinhouse HQ", "Deadcat"], base))


class GivesAndTakes(unittest.TestCase):
    def test_multi_item_handover_checks_quantity_on_the_consuming_line(self):
        b = builder.ModBuilder("fixture")
        item = "meat-test"
        line_id = b.line("Here are the rations.", refs={"take item": [(item, 3)]})
        b.dialogue("rations_report", [(line_id, 0)], refs={"target has item": [(item, 1)]})

        manifest = meitou_target.convert([b])
        records = {record["sid"]: record for record in b.records}
        line = records[line_id]
        code = manifest["takeItems"][0]["code"]
        self.assertEqual(item, manifest["takeItems"][0]["item"])
        self.assertIn((code, 3), [(records[r[0]]["int"]["action name"], r[1]) for r in line["ref"]["effects"]])
        self.assertIn((code, 2, 1, 2), [
            (records[r[0]]["int"]["condition name"], records[r[0]]["int"]["compare by"], records[r[0]]["int"]["who"], r[1])
            for r in line["ref"].get("conditions", [])
        ])


class RecoveryCells(unittest.TestCase):
    def test_sayos_cell_has_at_most_two_generic_scouts_and_preserves_old_ids(self):
        class FixtureDb:
            records = {
                ("character", "Sand Ninja"): builder._rec(0, "ninja", "Sand Ninja"),
                ("squad", "Sand ninja cell"): builder._rec(1, "cell", "Sand ninja cell"),
                ("faction", "Sand ninjas"): builder._rec(14, "sand", "Sand ninjas"),
                ("biome", "Desert"): builder._rec(95, "desert", "Desert"),
                ("zone", "Shem"): builder._rec(95, "shem", "Shem"),
                ("item", "Animal Teeth"): builder._rec(7, "teeth", "Animal Teeth"),
            }

            def find(self, kind, name):
                record = self.records.get((kind, name))
                return [record] if record else []

        template = FixtureDb.records[("squad", "Sand ninja cell")]
        template["ref"] = {"slaves": [("unwanted", 1, 1, 0)], "squad2": [("extra", 5, 8, 0)]}
        spec = {
            "name": "Sayo of the Grey Ribbon", "template": "Sand Ninja", "squad_template": "Sand ninja cell",
            "faction": "Sand ninjas", "biomes": ["Desert"], "zones": ["Shem"],
        }
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, FixtureDb(), tokens=set())
        compiler.target = "meitou"
        compiler.make_outlaw(spec)
        self.assertFalse(compiler.errors)
        camp = compiler.camps[0]
        manifest = meitou_target.convert([b], camps=compiler.camps)
        self.assertEqual(camp["infiltrators"], manifest["camps"][0]["infiltrators"])
        records = {record["sid"]: record for record in b.records}
        squad = records[camp["infiltrators"]]
        scout_id = squad["ref"]["leader"][0][0]
        self.assertEqual({"leader", "squad", "faction"}, squad["ref"].keys())
        self.assertEqual([(scout_id, 1, 0, 0)], squad["ref"]["leader"])
        self.assertEqual([(scout_id, 0, 1, 0)], squad["ref"]["squad"])
        self.assertTrue(squad["bool"]["dont multiply"])
        self.assertFalse(records[scout_id]["bool"]["unique"])
        self.assertEqual(65, records[scout_id]["int"]["stealth stats"])
        self.assertEqual("1-fixture.mod", camp["character"])
        self.assertEqual("2-fixture.mod", camp["squad"])
        self.assertEqual("4-fixture.mod", camp["reprisal"])


class CampReports(unittest.TestCase):
    def test_only_a_camp_direction_line_records_a_report_for_the_correct_camp(self):
        b = builder.ModBuilder("fixture")
        report = b.line("Look /LWDIR_0/ /LWNEAR_0/.")
        talk = b.line("Watch the roads.")
        b.dialogue("on_bad_pete_where_sight", [(report, 0)])
        b.dialogue("on_bad_pete_1_sight", [(talk, 0)])
        manifest = meitou_target.convert([b], camps=[{"name": "Bad Pete", "character": "pete", "squad": "gang", "biomes": []}])
        by_id = {r["sid"]: r for r in b.records}
        code = manifest["campNews"]["report"]
        def recorded(sid):
            return [value for effect, value, *_ in by_id[sid]["ref"]["effects"]
                    if by_id[effect]["int"]["action name"] == code]
        self.assertEqual([manifest["camps"][0]["index"]], recorded(report))
        self.assertEqual([], recorded(talk))


class OutlawTokens(unittest.TestCase):
    def test_custom_names_and_stories_keep_the_old_item_and_inventory_ids(self):
        class FixtureDb:
            kinds = {"character": 0, "squad": 1, "item": 7}

            def find(self, kind, name):
                if kind not in self.kinds:
                    return []
                return [builder._rec(self.kinds[kind], f"{kind}-test", name)]

        def cook(token):
            b = builder.ModBuilder("fixture")
            c = content.Compiler(b, FixtureDb(), tokens=set())
            c.target = "meitou"
            spec = {"name": "Orsa Quillon", "template": "Dust Boss", "squad_template": "Dust Bandit squad"}
            if token is not None:
                spec["token"] = token
            c.make_outlaw(spec)
            self.assertFalse(c.errors)
            return b.records, c.created

        old, _ = cook(None)
        name = "Orsa's Knotted Toll Rope"
        new, aliases = cook({"name": name, "description": "The knots mark Orsa's toll road."})
        self.assertEqual([r["sid"] for r in old], [r["sid"] for r in new])
        token = next(r for r in new if r["name"] == name)
        self.assertEqual("3-fixture.mod", token["sid"])
        self.assertEqual(11, token["int"]["slot"])
        self.assertIn("The knots mark Orsa's toll road.", token["str"]["description"])
        self.assertIn((token["sid"], 1, 0, 0), new[0]["ref"]["inventory"])
        self.assertEqual(token["sid"], aliases[("item", "Orsa Quillon's Token")])

    def test_a_successor_token_adds_one_reserved_record_without_shifting_old_ids(self):
        class FixtureDb:
            kinds = {"character": 0, "squad": 1, "item": 7}

            def find(self, kind, name):
                if kind not in self.kinds:
                    return []
                return [builder._rec(self.kinds[kind], f"{kind}-test", name)]

        def cook(token):
            b = builder.ModBuilder("fixture")
            c = content.Compiler(b, FixtureDb(), tokens=set())
            c.target = "meitou"
            successor = {"name": "Benna Quillon", "story": "She took over the road toll."}
            if token is not None:
                successor["token"] = token
            c.make_outlaw({"name": "Orsa Quillon", "template": "Dust Boss", "squad_template": "Dust Bandit squad",
                           "successor": successor})
            self.assertFalse(c.errors)
            return b.records, c.camps[0]["successor"]["character"]

        old, _ = cook(None)
        new, actor = cook({"name": "Benna's Re-knotted Toll Rope", "id": 951100})
        token = "951100-fixture.mod"
        self.assertEqual([r["sid"] for r in old], [r["sid"] for r in new if r["sid"] != token])
        records = {record["sid"]: record for record in new}
        self.assertIn(token, records)
        self.assertEqual("Benna's Re-knotted Toll Rope", records[token]["name"])
        self.assertIn("She took over the road toll.", records[token]["str"]["description"])
        self.assertIn((token, 1, 0, 0), records[actor]["ref"]["inventory"])

    def test_all_current_outlaws_have_a_different_named_token(self):
        import json
        from pathlib import Path

        root = Path(__file__).with_name("content")
        records = [entry for pack in ("outlaws.json", "recruits.json")
                   for entry in json.loads((root / pack).read_text(encoding="utf-8"))["outlaws"]]
        self.assertEqual(36, len(records))
        self.assertEqual(len(records), len({r["token"]["name"] for r in records}))
        self.assertTrue(all(r["token"]["description"] for r in records))
        successors = [r["successor"]["token"] for r in records]
        self.assertEqual(36, len({token["name"] for token in successors}))
        self.assertEqual(set(range(951100, 951136)), {token["id"] for token in successors})


class Criers(unittest.TestCase):
    def test_a_crier_copy_reaches_towns_whose_faction_has_no_news_of_its_own(self):
        # The Hub (Holy Nation Outlaws) and the prosperous United Cities towns (Empire Peasants) had no crier lines: their criers stayed
        # silent in play. A news line for drifters or the United Cities is now called out there too.
        class NoDb:
            def find(self, kind, name):
                return []

        compiler = content.Compiler(builder.ModBuilder("fixture"), NoDb(), tokens=set())
        compiler.target = "meitou"
        copies = []
        compiler.build_dialogue = copies.append          # the copy is built through self: catch it instead
        news = {"id": "wn_test_march", "event": "EV_I_SEE_NEUTRAL_SQUAD", "factions": ["Drifters", "United Cities"],
                "lines": [{"say": ["The Holy Nation marches."]}]}
        try:
            content.Compiler.build_dialogue(compiler, news)
        except Exception:
            pass                                         # building the news line itself needs game records; only its copy is checked
        self.assertEqual(1, len(copies))
        self.assertEqual(["Drifters", "United Cities", "Holy Nation Outlaws", "Empire Peasants"], copies[0]["factions"])
        self.assertEqual(["Drifters", "United Cities"], news["factions"])

class RetiredPrototype(unittest.TestCase):
    def test_no_guide_outside_the_archive_has_the_retired_lua_install_steps(self):
        from pathlib import Path

        for guide in sorted(Path(__file__).parent.glob("*.md")):
            with self.subTest(guide=guide.name):
                self.assertNotIn("double-click `install_all_with_lua.bat`", guide.read_text(encoding="utf-8"))

    def test_build_cli_no_longer_offers_the_prototype_installer(self):
        import contextlib
        import io
        from unittest.mock import patch

        # The CLI's help does not need the optional game-data reader.
        with patch.dict(sys.modules, {"fcs_reader": types.ModuleType("fcs_reader")}):
            import build_mod
            output = io.StringIO()
            with contextlib.redirect_stdout(output), self.assertRaises(SystemExit) as exit_status:
                build_mod.main(["--help"])

        self.assertEqual(0, exit_status.exception.code)
        self.assertIn("--install", output.getvalue())
        self.assertIn("--target {kenshi,meitou}", output.getvalue())
        self.assertNotIn("--with-lua", output.getvalue())


class Carries(unittest.TestCase):
    def test_carries_gets_its_own_code_range_and_item_set(self):
        b = builder.ModBuilder("fixture")
        db = types.SimpleNamespace(recs={}, find=lambda kind, name: [{"sid": name + "-sid"}] if kind in ("item", "armour") else [])
        compiler = content.Compiler(b, db)
        compiler.target = "meitou"
        compiler.packages_for = lambda *args: ["fixture package"]
        compiler.not_trade = lambda packages: packages
        compiler.build_dialogue({"id": "ci_goggles", "event": "EV_I_SEE_NEUTRAL_SQUAD", "factions": ["Drifters"], "chance": 25,
                                 "lw_if": [{"carries": ["Goggles", "Hat"]}], "lines": [{"say": ["Stormgoggles."]}]})
        compiler.build_dialogue({"id": "ci_seal", "event": "EV_I_SEE_NEUTRAL_SQUAD", "factions": ["Drifters"], "chance": 25,
                                 "lw_if": [{"carries": "Seal"}], "lines": [{"say": ["The seal."]}]})
        self.assertEqual([], [e for e in compiler.errors if "carries" in e])
        manifest = meitou_target.convert([b], lw_marks=compiler.lw_marks, lw_effects=getattr(compiler, "lw_effects", ()))
        self.assertEqual([{"code": meitou_target.CARRIED_BASE, "items": ["Goggles-sid", "Hat-sid"], "company": None},
                          {"code": meitou_target.CARRIED_BASE + 1, "items": ["Seal-sid"], "company": None}], manifest["carried"])
        self.assertTrue(all(m[2] == 1 and m[3] == 2 and m[4] == 0 for m in compiler.lw_marks))   # the target, more than 0



class CrierEventIsTheCriersAlone(unittest.TestCase):
    """A player's log (#2207): "That's how a proper outpost should look." at Sho-Battai on day 1, from a player with no buildings. On Meitou
    only the crier fires EV_I_SEE_PLAYER_NICE_BUILDING, so the outpost compliments on it came out when a crier called."""

    def compile(self, d, target="meitou"):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = target
        compiler.packages_for = lambda *_: ["npc-pack"]
        compiler.build_dialogue(dict(d, lines=[{"say": ["That's how a proper outpost should look."]}]))
        return compiler.stats

    def test_outpost_compliments_are_left_out_of_the_meitou_build(self):
        stats = self.compile({"id": "bl_uc_nice_ally", "event": "EV_I_SEE_PLAYER_NICE_BUILDING"})
        self.assertEqual(1, stats.get("crier_event_kept_clear"))

    def test_the_criers_own_lines_stay(self):
        stats = self.compile({"id": "cr_uc", "event": "EV_I_SEE_PLAYER_NICE_BUILDING"})
        self.assertIsNone(stats.get("crier_event_kept_clear"))

    def test_the_kenshi_build_keeps_the_compliments(self):
        stats = self.compile({"id": "bl_uc_nice_ally", "event": "EV_I_SEE_PLAYER_NICE_BUILDING"}, target="kenshi")
        self.assertIsNone(stats.get("crier_event_kept_clear"))

class HeatRemarksOnSightCostNothing(unittest.TestCase):
    """Discord 2026-12-08 (Bric3d): United Cities guards who only saw the squad in a town where it was wanted put a 1500 bounty "for None"
    on whoever they looked at (twice on the same man) and took 2 off the relations each time. A remark on sight reacts to the heat; it
    never adds a bounty or a relation hit (the crimes that raised the heat already did)."""

    def test_no_sight_remark_in_any_pack_posts_a_bounty_or_moves_relations(self):
        # It read only heat.json until 2026-12-22, while the boss and everyday packs did the same thing (SWEEP.md F27). What a faction thinks of a
        # deed goes through lw_do {"deed", "relations"}, once per faction; the title remarks (*_once) lock themselves.
        import json
        def effects(node):
            if isinstance(node, list):
                for x in node:
                    yield from effects(x)
            elif isinstance(node, dict):
                yield from node.get("effects") or []
                for key, x in node.items():
                    if key != "effects":
                        yield from effects(x)
        bad, read = [], 0
        for path in sorted((Path(__file__).parent / "content").glob("[!_]*.json")):
            pack = json.loads(path.read_text(encoding="utf-8"))
            for d in pack.get("dialogues", []) if isinstance(pack, dict) else []:
                if d.get("event") in ("EV_I_SEE_NEUTRAL_SQUAD", "EV_I_SEE_ENEMY_PLAYER", "EV_I_SEE_ALLY_PLAYER") and not d["id"].endswith("_once"):
                    read += 1
                    bad += [(path.name, d["id"], e[0]) for e in effects(d.get("lines", []))
                            if e[0] in ("DA_ASSIGN_BOUNTY", "DA_AFFECT_RELATIONS")]
        self.assertGreater(read, 500)
        self.assertEqual([], bad)

    def test_witnessed_assaults_still_raise_the_price(self):
        import json
        pack = json.loads((Path(__file__).parent / "content" / "heat.json").read_text(encoding="utf-8"))
        priced = [d["id"] for d in pack["dialogues"] if d["event"] == "EV_WITNESS_GENERIC_ASSAULT"
                  and any(e[0] == "DA_ASSIGN_BOUNTY" for line in d.get("lines", []) for e in line.get("effects") or [])]
        self.assertIn("ht_uc_bounty_hot", priced)


class TrainingDummyRemarksAreOnlyWords(unittest.TestCase):
    """SWEEP.md F34: vanilla warns someone at a practice dummy three or four times first. Our lines attacked and raised the alarm at once."""

    def test_nobody_attacks_over_a_first_go_at_a_dummy(self):
        import json
        found, bad = 0, []
        for path in sorted((Path(__file__).parent / "content").glob("[!_]*.json")):
            pack = json.loads(path.read_text(encoding="utf-8"))
            for d in pack.get("dialogues", []) if isinstance(pack, dict) else []:
                if d.get("event") == "EV_USING_MY_TRAINING_EQUIPMENT":
                    found += 1
                    bad += [(d["id"], e[0]) for line in d["lines"] for e in line.get("effects") or [] if "ATTACK" in e[0] or e[0] == "DA_CRIME_ALARM"]
        self.assertEqual(8, found)
        self.assertEqual([], bad)


class ContrabandChecksStayQuiet(unittest.TestCase):
    """Discord 2026-12-08: United Cities nobles in a squad kept getting caught with their own Bloodrum. On Meitou every DC_HAS_ILLEGAL_ITEM
    check that finds something posts "X has been discovered smuggling Y", so each of our contraband lines was another public discovery."""

    def compile(self, d, target="meitou"):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = target
        compiler.packages_for = lambda *_: ["npc-pack"]
        seen, chances = [], []
        build = compiler.condition
        compiler.condition = lambda c, ctx: (seen.append(c.get("cond")), build(c, ctx))[1]
        compiler.build_dialogue(dict(d, lines=[{"say": ["Your pack smells of something the statutes don't like."]}]))
        return compiler.stats, seen

    def test_people_who_are_not_the_law_say_nothing_on_meitou(self):
        stats, seen = self.compile({"id": "ev_ill_hounds", "event": "EV_I_SEE_NEUTRAL_SQUAD", "factions": ["Hounds"], "chance": 21,
                                    "if": [{"cond": "DC_HAS_ILLEGAL_ITEM", "who": "target", "value": 1}]})
        self.assertEqual(1, stats.get("contraband_witnesses_left_out"))
        self.assertEqual([], seen)

    def test_the_contraband_check_comes_after_every_other_condition(self):
        stats, seen = self.compile({"id": "ev_ill_uc_alarm", "event": "EV_I_SEE_NEUTRAL_SQUAD", "player_only": True, "chance": 12,
                                    "factions": ["United Cities"],
                                    "if": [{"cond": "DC_HAS_ILLEGAL_ITEM", "who": "target", "value": 1},
                                           {"cond": "DC_COPS_AROUND", "who": "me", "value": 1}]})
        self.assertEqual("DC_HAS_ILLEGAL_ITEM", seen[-1])
        self.assertEqual(5, len(seen))         # with "a player", "nobody's slave" and "not in a cage"
        self.assertEqual(1, stats.get("contraband_checks_quieted"))

    def chance(self, d, target="meitou"):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = target
        compiler.packages_for = lambda *_: ["npc-pack"]
        got = {}
        made = b.dialogue
        b.dialogue = lambda *a, **k: (got.update(chance=k.get("chance")), made(*a, **k))[1]
        compiler.build_dialogue(dict(d, lines=[{"say": ["Contraband carries a fee."]}]))
        return got.get("chance")

    def test_the_laws_remarks_and_bribes_roll_half_as_often(self):
        ill = [{"cond": "DC_HAS_ILLEGAL_ITEM", "who": "target", "value": 1}]
        uc = ["United Cities"]
        self.assertEqual(10, self.chance({"id": "ev_ill_uc", "event": "EV_I_SEE_NEUTRAL_SQUAD", "chance": 21, "if": ill, "factions": uc}))
        self.assertEqual(10, self.chance({"id": "gb_br_uc_hon", "event": "EV_I_SEE_NEUTRAL_SQUAD", "chance": 21, "if": ill, "factions": uc}))
        self.assertEqual(21, self.chance({"id": "ev_ill_uc", "event": "EV_I_SEE_NEUTRAL_SQUAD", "chance": 21, "if": ill}, target="kenshi"))

    def test_the_heat_lines_keep_their_chance(self):
        ill = [{"cond": "DC_HAS_ILLEGAL_ITEM", "who": "target", "value": 1}]
        self.assertEqual(50, self.chance({"id": "ht_uc_raise_contraband", "event": "EV_I_SEE_NEUTRAL_SQUAD", "chance": 50, "if": ill,
                                          "factions": ["United Cities"]}))

    # Discord 2026-12-19 (Jame): any citizen of the faction "detected" contraband on sight and posted the discovery, again and again.
    # Vanilla checks contraband only in its guards' searches, so on Meitou only the law's own packages say these lines.
    def attached(self, d):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        asked = []
        compiler.packages_for = lambda spec, facs, ctx: (asked.append((list(spec.get("packages") or []), list(facs))), ["pk"])[1]
        compiler.looks = lambda kind, names, ctx: list(names or [])
        compiler.build_dialogue(dict(d, lines=[{"say": ["That pack is heavier than it should be."]}]))
        return compiler.stats, asked

    def test_only_the_law_notices_contraband(self):
        ill = [{"cond": "DC_HAS_ILLEGAL_ITEM", "who": "target", "value": 1}]
        stats, asked = self.attached({"id": "ht_uc_raise_contraband", "event": "EV_I_SEE_NEUTRAL_SQUAD", "chance": 50, "if": ill,
                                      "factions": ["United Cities"]})
        self.assertEqual([(sorted(content.CONTRABAND_LAW["United Cities"]), [])], asked)
        stats, asked = self.attached({"id": "gb_br_hn_hon", "event": "EV_I_SEE_NEUTRAL_SQUAD", "chance": 21, "if": ill,
                                      "packages": ["Holy Nation Paladin", "Holy Priest", "Shop Guard Holy"]})
        self.assertEqual([(["Holy Nation Paladin"], [])], asked)

    def test_slavers_and_others_with_no_law_say_nothing(self):
        ill = [{"cond": "DC_HAS_ILLEGAL_ITEM", "who": "target", "value": 1}]
        for d in ({"id": "ev_ill_slaver", "factions": ["Slave Traders", "Manhunters"]},
                  {"id": "ht_mp_raise_contraband", "factions": ["Mercenary Police"]}):
            stats, asked = self.attached(dict(d, event="EV_I_SEE_NEUTRAL_SQUAD", chance=18, **{"if": ill}))
            self.assertEqual([], asked)
            self.assertEqual(1, stats.get("contraband_not_law_left_out"))

    def test_every_law_package_is_in_the_game(self):
        kdata = os.environ.get("TWR_GAME_DATA")
        if not kdata:
            self.skipTest("TWR_GAME_DATA not set")
        import gamedb
        db = gamedb.GameDB(kdata, masters_only=True)
        for name in content.CONTRABAND_LAW_PACKAGES:
            self.assertTrue(db.find("package", name), name)

    def test_the_kenshi_build_keeps_them_all(self):
        stats, seen = self.compile({"id": "ev_ill_hounds", "event": "EV_I_SEE_NEUTRAL_SQUAD", "chance": 21,
                                    "if": [{"cond": "DC_HAS_ILLEGAL_ITEM", "who": "target", "value": 1},
                                           {"cond": "DC_COPS_AROUND", "who": "me", "value": 1}]}, target="kenshi")
        self.assertIsNone(stats.get("contraband_witnesses_left_out"))
        self.assertEqual("DC_HAS_ILLEGAL_ITEM", seen[0])


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class NobodyHiresASlave(unittest.TestCase):
    """On the bench (2026-12-30) a Holy Sentinel at Rebirth offered his own shackled slave 8,500 cats to hunt a runaway, and the slave could accept."""

    def test_every_offer_asks_that_nobody_holds_the_listener(self):
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        offers = [r for r in recs.values() if r["sid"].endswith("LivingWasteland.mod") and r["name"].endswith((" - offer", "_offer"))]
        self.assertGreater(len(offers), 100)
        asks = lambda r: any(recs[c[0]]["int"].get("condition name") == meitou_target.UNHELD_CODE and recs[c[0]]["int"].get("who") == 1 and c[1] == 1
                             for c in r["ref"].get("conditions", []) if c[0] in recs)
        self.assertEqual([], [r["name"] for r in offers if not asks(r)])


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class TheSquadDoesNotGreetItself(unittest.TestCase):
    """A player's leader said the townsfolk's remarks to his own men: "You're with the Headtakers, aren't you." (Meitou #4406, 2026-12-30). The game
    has squadmates see an ally in each other (event 67), and the player's faction and some recruits have the same talk as townsfolk."""

    def test_every_remark_at_an_ally_asks_that_the_speaker_is_no_player(self):
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        at_ally = {sid for r in recs.values() if r["type"] == 73 for sid, *events in r["ref"].get("dialogs", [])
                   if builder.EV["EV_I_SEE_ALLY_PLAYER"] in events and sid.endswith("LivingWasteland.mod")}
        self.assertGreater(len(at_ally), 300)
        ask = builder.DC["DC_IS_PLAYER"]
        def outsider(r):
            return any(recs[c[0]]["int"].get("condition name") == ask and recs[c[0]]["int"].get("who") == 0 and c[1] == 0
                       for c in r["ref"].get("conditions", []) if c[0] in recs)
        self.assertEqual([], sorted(recs[s]["name"] for s in at_ally if not outsider(recs[s]))[:20])


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class NobodyGreetsARunawayInShackles(unittest.TestCase):
    def test_the_night_guard_asks_that_nobody_is_a_slave(self):
        """A Holy Sentinel at Stack to a runaway in shackles: "Abroad after dark? State your business" (bench, 2026-12-30)."""
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        guard = next(r for s, r in recs.items() if s.endswith("LivingWasteland.mod") and r["type"] == 18 and any(
            "Abroad after dark?" in str(recs[l[0]].get("str", {}).get("text0")) for l in r["ref"].get("lines", []) if l[0] in recs))
        asked = {(recs[c[0]]["int"].get("condition name"), recs[c[0]]["int"].get("who"), c[1]) for c in guard["ref"].get("conditions", []) if c[0] in recs}
        self.assertIn((builder.DC["DC_IS_SLAVE"], 1, 0), asked)                    # Meitou's covers one on the run in shackles too
        self.assertNotIn((builder.DC["DC_IS_ESCAPED_SLAVE"], 1, 0), asked)         # its other one, the ex-slave: four silent days (2.220)


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class TalkCheckAsksAboutTheListener(unittest.TestCase):
    # Roadmap 2.147: the check meant to keep our lines off hosted guests and card players tested the speaker twice. It asks about the
    # listener wherever there is one, and never makes Meitou pick a squadmate as the listener of a line said to nobody.
    def test_only_lines_with_a_listener_ask_about_them(self):
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        events = {}
        for r in recs.values():
            if r["type"] == 73:
                for sid, event, *_ in r["ref"].get("dialogs", []):
                    events.setdefault(sid, set()).add(event)
        seen_or_beaten = {builder.EV[name] for name in meitou_target.EVENTS_WITH_A_LISTENER}
        asked = quiet = 0
        for r in recs.values():
            if r["type"] != 18:
                continue
            checks = [recs[c[0]]["int"] for c in r["ref"].get("conditions", []) if c[0] in recs]
            ours = [c for c in checks if c.get("condition name") == meitou_target.TALK_CODE]
            if not ours or r["sid"] not in events:
                continue
            self.assertEqual(1, len(ours), r["name"])
            others = [c for c in checks if c is not ours[0] and c.get("who")]
            if events[r["sid"]] <= seen_or_beaten:
                self.assertEqual(1, ours[0]["who"], r["name"])
                asked += 1
            elif not others:
                self.assertEqual(0, ours[0]["who"], r["name"])
                quiet += 1
        self.assertGreater(asked, 2000)
        self.assertGreater(quiet, 200)

class OnePersonOneVoice(unittest.TestCase):
    # Roadmap 2.198: one gate guard said 12 of our lines in six minutes, as several people. The talk check's value carries who must have rested
    # and whose secret a line is; the lines that count as said carry the effect.
    @classmethod
    def setUpClass(cls):
        recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        cls.value, cls.marks = {}, {}
        for r in recs.values():
            if r["type"] == 18:
                for c in r["ref"].get("conditions", []):
                    if recs.get(c[0], {"int": {}})["int"].get("condition name") == meitou_target.TALK_CODE:
                        cls.value[r["name"]] = c[1]
                        cls.marks[r["name"]] = {e[1] for sid, *_ in r["ref"].get("lines", []) if sid in recs
                                                for e in recs[sid]["ref"].get("effects", [])
                                                if recs.get(e[0], {"int": {}})["int"].get("action name") == meitou_target.SPOKE_CODE}

    def test_small_talk_rests_and_warnings_news_and_bar_talk_do_not(self):
        for name in ("hw_watch_f_armed", "gb_hn_f_armed_gate", "gb_hn_f_alone_gate", "uc_hub_neut", "ev_mem_hn_new", "hz_hn_face"):
            self.assertEqual(2, self.value[name], name)
            self.assertEqual({0}, self.marks[name], name)
        for name, value in self.value.items():
            if name.startswith(("ht_", "gb_toll", "on_", "wn_")) or re.search(r"_bar(_|$)", name) and not name.startswith("ds_"):
                self.assertEqual(1, value, name)
        self.assertGreater(sum(v == 2 for v in self.value.values()), 700)

    def test_every_line_of_a_shared_secret_belongs_to_it(self):
        found = 0
        for group in meitou_target.SECRETS:
            for i, prefix in enumerate(group, 1):
                for name, value in self.value.items():
                    if name.startswith(prefix):
                        self.assertEqual(100 * len(group) + 10 * i, value // 10 * 10, name)
                        self.assertEqual({i}, self.marks[name], name)
                        found += 1
        self.assertGreater(found, 70)
        self.assertEqual(211 + 1, self.value["ds_sib_errand"])


if __name__ == "__main__":
    unittest.main()


class OfferTagTests(unittest.TestCase):
    """The patch 102 census: Meitou's default personality pool leaves out Maniacal, so jobs spread onto it had almost no giver."""

    def test_no_job_is_spread_onto_maniacal(self):
        import content
        keys = [f"job{i}" for i in range(300)]
        self.assertFalse([k for k in keys if content.offer_tag(k) == content.PERSONALITY["Maniacal"]])

    def test_other_jobs_keep_their_tag(self):
        import content
        for k in (f"job{i}" for i in range(300)):
            before = content.OFFER_TAGS[sum(ord(c) for c in k) % len(content.OFFER_TAGS)]
            if before != content.PERSONALITY["Maniacal"]:
                self.assertEqual(before, content.offer_tag(k))

    def test_a_contract_reaches_half_the_pool_and_keeps_its_old_givers(self):
        # cv test (2026-12-13): no guard in Stoat offered the starter contract; one tag of six reached about 1 in 6 of the givers
        import content
        for k in (f"contract{i}" for i in range(300)):
            tags = content.contract_offer_tags(k)
            self.assertEqual(content.CONTRACT_OFFER_SPREAD, len(set(tags)))
            self.assertEqual(content.offer_tag(k), tags[0])
            self.assertNotIn(content.PERSONALITY["Maniacal"], tags)


class RewardTextTests(unittest.TestCase):
    def test_a_reward_placeholder_is_filled_and_not_doubled(self):
        # cv test (2026-12-13): a Samurai Police said "We've put up {reward} for her. It pays 1100 cats."
        said = content.with_reward(["We've put up {reward} for her."], 1100)
        self.assertEqual(["We've put up 1100 cats for her."], said)
        with self.assertRaises(ValueError):
            content.with_reward(["Bring {rewrad} back."], 1100)


class LawPackageTests(unittest.TestCase):
    def test_uc_police_get_a_package_of_ours_and_the_chief_keeps_his_own(self):
        # cv test (2026-12-13): Samurai Police speak from the "police" package they share with the Police Chief, whose bounty desk keeps
        # that package free of our talk, so no policeman offered a contract
        recs = {sid: builder._rec(T["character"], sid, name) for sid, name in
                (("p1", "Samurai Police"), ("p2", "Police Sergeant"), ("p3", "Police Chief"))}
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs=recs, find=lambda *_: [], get=recs.get))
        law = compiler.law_package("United Cities")
        self.assertEqual(law, compiler.law_package("United Cities"))
        self.assertIsNone(compiler.law_package("The Holy Nation"))
        self.assertEqual({"p1", "p2"}, set(b._ref_changes))
        for change in b._ref_changes.values():
            self.assertEqual([(law, 0, 0, 0)], change["refs"]["dialogue package"])
        self.assertEqual(1, sum(1 for r in b.records if r["sid"] == law))


class FarNews(unittest.TestCase):
    def test_far_place_gets_its_own_code_range_and_town(self):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.look = lambda _kind, name, _ctx: name
        compiler.packages_for = lambda *args: ["fixture package"]
        compiler.not_trade = lambda packages: packages
        compiler.states["Boss killed by player"] = "boss-state"
        compiler.build_dialogue({"id": "fn_boss_dead", "event": "EV_BAR_TALK", "factions": ["Drifters"], "chance": 30,
                                 "states": [["Boss killed by player", True]], "lw_if": [{"far_place": "Market"}],
                                 "lines": [{"say": ["Somebody big died, I think."]}]})
        manifest = meitou_target.convert([b], lw_marks=compiler.lw_marks, lw_effects=getattr(compiler, "lw_effects", ()))
        self.assertEqual([{"town": "Market", "code": meitou_target.FARPLACE_BASE}], manifest["farPlaces"])
        self.assertEqual([], manifest["nearPlaces"])

    def test_generated_far_news_is_up_to_date(self):
        import gen_far_news
        import json
        built = gen_far_news.build()
        on_disk = json.loads(Path(gen_far_news.OUT).read_text(encoding="utf-8"))
        self.assertEqual(built, on_disk, "run python3 gen_far_news.py")
        self.assertTrue(all(d["lw_if"][0].get("far_place") for d in built["dialogues"]))

class FriendlyLinesAndHeat(unittest.TestCase):
    """A player's log (#2188): a Bark shopkeeper praised a squad Bark was hunting for burglary; relations stay high while unseen thefts
    heat a town, so warmth gated on good relations also needs the town's heat below wanted."""

    def compile(self, cond):
        b = builder.ModBuilder("fixture")
        compiler = content.Compiler(b, types.SimpleNamespace(recs={}, find=lambda *_: []))
        compiler.target = "meitou"
        compiler.packages_for = lambda *_: ["npc-pack"]
        compiler.build_dialogue({"id": "nice_fixture", "event": "EV_PLAYER_TALK_TO_ME", "if": [cond],
                                 "lines": [{"say": ["You have a talent for this."]}]})
        return [m for m in getattr(compiler, "lw_marks", []) if m[1] == "heat"]

    def test_warmth_from_good_relations_is_gated_below_wanted(self):
        marks = self.compile({"cond": "DC_RELATIONS", "who": "me", "cmp": ">", "value": 39})
        self.assertEqual(1, len(marks))
        _, _, who, compare_by, value = marks[0]
        self.assertEqual((0, 1, 14), (who, compare_by, value))     # the speaker's town, heat < 14

    def test_other_lines_are_left_alone(self):
        self.assertEqual([], self.compile({"cond": "DC_RELATIONS", "who": "me", "cmp": "<", "value": -30}))
        self.assertEqual([], self.compile({"cond": "DC_RELATIONS", "who": "me", "cmp": ">", "value": 5}))



class RetiredGateTest(unittest.TestCase):
    def test_gate_is_not_a_new_encounter(self):
        content_dir = Path(__file__).parent / "content"

        def pack(name):
            return json.loads((content_dir / (name + ".json")).read_text(encoding="utf-8"))

        camp = pack("cannibals_data")
        self.assertFalse(any(ref[0] == "The Gate" for rec in camp["changes"] if rec["kind"] == "zone"
                             for ref in rec.get("ref_add", {}).get("nests", [])))
        self.assertNotIn("Play Test Squad - Gate", {r["name"] for r in pack("x_starts")["clones"]})
        self.assertNotIn("gr_squad_gate_hungry", {r["id"] for r in pack("gate_reactions")["dialogues"]})
        self.assertFalse(any(r["id"].startswith("cn_wh_r_") and r.get("factions") != ["Gate Folk"]
                             for r in pack("cannibals_text")["dialogues"]))


class SaidMarks(unittest.TestCase):
    """Roadmap 2.81: each Talk To root of ours logs itself through a no-op effect on its opening lines; bubbles get none."""
    def test_talk_roots_get_one_said_effect_per_opening_line_and_bubbles_none(self):
        b = builder.ModBuilder("fixture")
        first, second = b.line("Well met."), b.line("What do you want?")
        talk = b.dialogue("lw_fixture_talk", [(first, 50), (second, 50)])
        bark = b.dialogue("lw_fixture_bark", [(b.line("Move along."), 100)])
        b.attach("vanilla-package", talk, "EV_PLAYER_TALK_TO_ME")
        b.attach("vanilla-package", bark, "EV_I_SEE_NEUTRAL_SQUAD")
        manifest = meitou_target.convert([b])
        self.assertEqual(["lw_fixture_talk"], manifest["said"]["roots"])
        records = {r["sid"]: r for r in b.records}
        code = manifest["said"]["code"]
        def said(sid):
            return [value for action, value, *_ in records[sid]["ref"].get("effects", [])
                    if records[action]["int"].get("action name") == code]
        self.assertEqual([0], said(first))
        self.assertEqual([0], said(second))
        bark_line = records[bark]["ref"]["lines"][0][0]
        self.assertEqual([], said(bark_line))
        actions = {a for sid in (first, second) for a, *_ in records[sid]["ref"]["effects"]}
        self.assertEqual(1, len(actions))   # one shared action record per mod file

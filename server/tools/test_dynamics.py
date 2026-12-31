"""Offline tests for dynamics.py, lore_progress.py and voices tier logic.

Run from server/tools:  python -m unittest test_dynamics -v
No game, network or model needed.
"""
import json
import os
import sys
import tempfile
import time
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(HERE)
sys.path.insert(0, os.path.join(SERVER, "scripts"))
import dynamics  # noqa: E402
import lore_progress  # noqa: E402
import voices  # noqa: E402

CONFIG = os.path.join(SERVER, "config")

STRONG = {"strength": 80, "dexterity": 70, "toughness": 75, "perception": 60, "katanas": 85, "melee_attack": 80, "dodge": 70}
WEAK = {"strength": 20, "dexterity": 25, "toughness": 20, "perception": 30, "melee_attack": 15}


def bandit(hunger=50, stats=None, relation=-60, money=40, nearby=None):
    return {
        "faction": "Dust Bandits", "relation": relation, "money": money,
        "stats": stats if stats is not None else WEAK,
        "medical": {"hunger": hunger, "blood": 100, "max_blood": 100, "blood_rate": 0.0},
        "nearby": nearby or [],
    }


def player(stats=None, money=500, inv=None):
    return {"type": "player", "faction": "Nameless", "money": money,
            "stats": stats if stats is not None else STRONG, "inventory": inv or []}


class AssessTests(unittest.TestCase):
    def setUp(self):
        dynamics.init(CONFIG)
        dynamics.persuasion_reset()
        dynamics.negotiation_reset()
        dynamics.clear_observations()

    def test_strong_player_has_leverage_over_weak_bandit(self):
        a = dynamics.assess(bandit(), player())
        self.assertGreater(a["leverage"], 0.2)
        self.assertEqual(a["ratio_label"], "FAR STRONGER than you")

    def test_weak_player_has_negative_leverage(self):
        a = dynamics.assess(bandit(stats=STRONG), player(stats=WEAK))
        self.assertLess(a["leverage"], -0.2)

    def test_unknown_player_stats_do_not_crash(self):
        p = player()
        p.pop("stats")
        a = dynamics.assess(bandit(), p)
        self.assertIsNone(a["ratio"])
        self.assertIn("UNKNOWN", a["ratio_label"])

    def test_desperation(self):
        self.assertEqual(dynamics.assess(bandit(hunger=50), player())["desperation"], 2)
        self.assertEqual(dynamics.assess(bandit(hunger=200), player())["desperation"], 1)
        self.assertEqual(dynamics.assess(bandit(hunger=290), player())["desperation"], 0)

    def test_sides_counted_by_faction(self):
        near = [{"faction": "Dust Bandits", "dist": 10}, {"faction": "Dust Bandits", "dist": 12},
                {"faction": "Nameless", "dist": 5}, {"faction": "Dust Bandits", "dist": 500}]
        a = dynamics.assess(bandit(nearby=near), player())
        self.assertEqual((a["npc_side"], a["player_side"]), (3, 2))


class StandDownTests(unittest.TestCase):
    def setUp(self):
        dynamics.init(CONFIG)
        dynamics.clear_observations()

    def test_starving_bandit_with_food_and_good_words_stands_down(self):
        a = dynamics.assess(bandit(stats=STRONG), player(stats=STRONG))  # even match: leverage ~0
        label, _ = dynamics.stand_down_state(a, persuasion=1.0, offer_value=1.0)
        self.assertEqual(label, "WILLING")

    def test_words_alone_from_a_weak_player_do_not_work(self):
        a = dynamics.assess(bandit(stats=STRONG, hunger=290), player(stats=WEAK))
        label, _ = dynamics.stand_down_state(a, persuasion=1.0, offer_value=0.0)
        self.assertNotEqual(label, "WILLING")

    def test_food_offer_requires_hungry_speaker(self):
        dynamics.observe_inventory([{"name": "Dried Meat", "count": 3}], [{"name": "Dried Meat", "count": 0}])
        self.assertEqual(dynamics.observed_offer_value(0), 0.0)
        self.assertEqual(dynamics.observed_offer_value(2), 1.0)


class ObservationTests(unittest.TestCase):
    def setUp(self):
        dynamics.init(CONFIG)
        dynamics.clear_observations()

    def test_detects_items_leaving_pack(self):
        prev = [{"name": "Dried Meat", "count": 5}, {"name": "Iron Plate", "count": 1}]
        new = [{"name": "Dried Meat", "count": 2}, {"name": "Iron Plate", "count": 1}]
        obs = dynamics.observe_inventory(prev, new)
        self.assertEqual(len(obs), 1)
        self.assertEqual((obs[0]["item"], obs[0]["delta"], obs[0]["category"]), ("Dried Meat", 3, "food"))
        self.assertIn("UNCONFIRMED", dynamics.format_observation_block())

    def test_gains_are_ignored_and_old_observations_expire(self):
        dynamics.observe_inventory([], [{"name": "Dried Meat", "count": 3}])
        self.assertEqual(dynamics.recent_observations(), [])
        dynamics.observe_inventory([{"name": "Dried Meat", "count": 1}], [], now=time.time() - 9999)
        self.assertEqual(dynamics.recent_observations(), [])


class NegotiationTests(unittest.TestCase):
    def setUp(self):
        dynamics.init(CONFIG)
        dynamics.persuasion_reset()
        dynamics.negotiation_reset()

    def test_first_quoted_price_is_anchor(self):
        dynamics.note_npc_line("Kage", "The fee is 10,000 cats. Not a cat less.")
        dynamics.note_npc_line("Kage", "Fine, 9000 cats then.")
        st = dynamics.negotiation_get("Kage")
        self.assertEqual((st["anchor"], st["last"]), (10000, 9000))

    def test_strong_player_can_get_discount_but_not_free_entry(self):
        a = dynamics.assess(bandit(stats=WEAK), player(stats=STRONG))
        dynamics.note_npc_line("Kage", "Ten thousand? No: 10000 cats.")
        lo, hi = dynamics.price_bounds(10000, dynamics._flex(a, 2.0), npc_receives=True)
        self.assertLess(lo, 10000)
        self.assertGreaterEqual(lo, 5500)      # never below ~55% of the ask
        self.assertEqual(hi, 10000)

    def test_weak_player_cannot_win_a_discount(self):
        a = dynamics.assess(bandit(stats=STRONG), player(stats=WEAK))
        lo, hi = dynamics.price_bounds(10000, dynamics._flex(a, 0.0), npc_receives=True)
        self.assertEqual(lo, 10000)
        self.assertGreater(hi, 10000)          # NPC may press up, within gouge_max

    def test_clamp_pulls_a_too_generous_deal_back_into_range(self):
        a = dynamics.assess(bandit(stats=WEAK), player(stats=STRONG, money=50000))
        dynamics.note_npc_line("Kage", "The fee is 10000 cats.")
        text, actions, notes = dynamics.clamp_cat_actions(
            "Kage", "Fine, one cat and you are in.", ["[ACTION: TAKE_CATS: 1]"], a, 2.0)
        lo, _ = dynamics.price_bounds(10000, dynamics._flex(a, 2.0), True)
        self.assertEqual(actions, [f"[ACTION: TAKE_CATS: {lo}]"])
        self.assertTrue(notes)

    def test_cannot_take_more_than_the_player_has(self):
        a = dynamics.assess(bandit(), player(money=120))
        _, actions, _ = dynamics.clamp_cat_actions("X", "Pay up.", ["[ACTION: TAKE_CATS: 5000]"], a, 0.0)
        self.assertEqual(actions, ["[ACTION: TAKE_CATS: 120]"])

    def test_cannot_pay_more_than_the_npc_has(self):
        a = dynamics.assess(bandit(money=40), player())
        _, actions, _ = dynamics.clamp_cat_actions("X", "Here.", ["[ACTION: GIVE_CATS: 900]"], a, 0.0)
        self.assertEqual(actions, ["[ACTION: GIVE_CATS: 40]"])

    def test_price_violation_detected(self):
        a = dynamics.assess(bandit(stats=STRONG), player(stats=WEAK, money=100000))
        dynamics.note_npc_line("Kage", "10000 cats.")
        bad = dynamics.price_violations("Kage", "Done. [ACTION: TAKE_CATS: 100]", a, 0.0)
        self.assertEqual(len(bad), 1)


class GuardrailTests(unittest.TestCase):
    def setUp(self):
        dynamics.init(CONFIG)

    def test_take_item_player_lacks_is_dropped(self):
        p = player(inv=[{"name": "Dried Meat"}])
        acts, notes = dynamics.validate_actions(["[ACTION: TAKE_ITEM: Katana]"], {}, p)
        self.assertEqual(acts, [])
        self.assertTrue(notes)

    def test_take_item_player_has_is_kept(self):
        p = player(inv=[{"name": "Dried Meat"}])
        acts, _ = dynamics.validate_actions(["[ACTION: TAKE_ITEM: Dried Meat]"], {}, p)
        self.assertEqual(len(acts), 1)

    def test_faction_delta_clamped_and_single(self):
        acts, notes = dynamics.validate_actions(
            ["[ACTION: FACTION_RELATIONS: The Holy Nation: -80]", "[ACTION: FACTION_RELATIONS: United Cities: 5]"], {}, {})
        self.assertEqual(acts, ["[ACTION: FACTION_RELATIONS: The Holy Nation: -10]"])
        self.assertEqual(len(notes), 2)

    def test_action_count_capped(self):
        acts, _ = dynamics.validate_actions(["[ACTION: IDLE]"] * 6, {}, {})
        self.assertEqual(len(acts), 3)


class LedgerAndJudgeTests(unittest.TestCase):
    def setUp(self):
        dynamics.init(CONFIG)

    def test_ledger_records_executed_actions(self):
        d = {}
        dynamics.ledger_from_actions(d, ["[ACTION: TAKE_CATS: 200]", "[ACTION: GIVE_ITEM: Dried Meat]"], "[Day 3] ")
        self.assertEqual(len(d["Ledger"]), 2)
        self.assertIn("200 cats", dynamics.ledger_block(d))

    def test_ledger_is_capped(self):
        d = {}
        for i in range(100):
            dynamics.ledger_add(d, "deal", f"x{i}")
        self.assertEqual(len(d["Ledger"]), dynamics.settings()["ledger_max"])

    def test_parse_judge_is_lenient(self):
        r = dynamics.parse_judge('Sure! {"grade": 3, "tags": ["food"], "promise": "bring more", "credible_threat": false}')
        self.assertEqual((r["grade"], r["promise"]), (2, "bring more"))   # grade clamped to 2
        self.assertEqual(dynamics.parse_judge("garbage")["grade"], 0)
        self.assertEqual(dynamics.parse_judge(None)["grade"], 0)

    def test_judge_trigger_heuristics(self):
        a = dynamics.assess(bandit(hunger=290, relation=20), player())
        self.assertFalse(dynamics.should_judge("Nice weather.", a, False))
        self.assertTrue(dynamics.should_judge("I will pay 500 cats.", a, False))
        a2 = dynamics.assess(bandit(hunger=50), player())
        self.assertFalse(dynamics.should_judge("Hello.", a2, False))      # a bare greeting is not worth a model call
        self.assertTrue(dynamics.should_judge("Hello, I have food for you.", a2, False))
        self.assertTrue(dynamics.should_judge("Hello.", a2, True))        # but a standing offer is still judged

    def test_persuasion_fades_and_is_bounded(self):
        dynamics.persuasion_reset()
        for _ in range(10):
            dynamics.persuasion_update("N", 2)
        self.assertLessEqual(dynamics.persuasion_get("N"), 2.0)
        dynamics.persuasion_update("N", 0)
        self.assertLess(dynamics.persuasion_get("N"), 2.0)


class TagFormatTests(unittest.TestCase):
    """Both the normal and the old doubled tag forms must be understood and edited in place."""

    def setUp(self):
        dynamics.init(CONFIG)
        dynamics.negotiation_reset()

    def test_parse_tag_handles_plain_and_doubled(self):
        self.assertEqual(dynamics.parse_tag("[ACTION: TAKE_CATS: 7000]"), ("TAKE_CATS", "7000"))
        self.assertEqual(dynamics.parse_tag("[ACTION: TAKE_CATS: TAKE_CATS: 7000]"), ("TAKE_CATS", "7000"))
        self.assertEqual(dynamics.parse_tag("[ACTION: GIVE_ITEM: Dried Meat]"), ("GIVE_ITEM", "Dried Meat"))
        self.assertEqual(dynamics.parse_tag("[ACTION: FACTION_RELATIONS: The Holy Nation: -5]"),
                         ("FACTION_RELATIONS", "The Holy Nation: -5"))
        self.assertEqual(dynamics.parse_tag("[ATTACK]"), ("ATTACK", ""))
        self.assertEqual(dynamics.parse_tag("nonsense"), ("", ""))

    def test_clamp_works_on_doubled_tags_and_keeps_format(self):
        a = dynamics.assess(bandit(stats=WEAK), player(stats=STRONG, money=50000))
        dynamics.note_npc_line("K", "The fee is 10000 cats.")
        _, acts, notes = dynamics.clamp_cat_actions("K", "Deal.", ["[ACTION: TAKE_CATS: TAKE_CATS: 1]"], a, 2.0)
        self.assertEqual(len(acts), 1)
        self.assertTrue(acts[0].startswith("[ACTION: TAKE_CATS: TAKE_CATS: "))   # same shape, number edited in place
        self.assertTrue(notes)

    def test_unaffordable_price_drops_the_payment(self):
        a = dynamics.assess(bandit(), player(stats=STRONG, money=500))
        dynamics.note_npc_line("K", "The fee is 10000 cats.")
        text, acts, notes = dynamics.clamp_cat_actions("K", "Done.", ["[ACTION: TAKE_CATS: 7000]"], a, 2.0)
        self.assertEqual(acts, [])
        self.assertIn("cannot be afforded", notes[0])
        bad = dynamics.price_violations("K", "Done. [ACTION: TAKE_CATS: 7000]", a, 2.0)
        self.assertEqual(len(bad), 1)

    def test_negotiation_block_mentions_unaffordable(self):
        a = dynamics.assess(bandit(), player(money=500))
        dynamics.note_npc_line("K", "The fee is 10000 cats.")
        self.assertIn("cannot afford", dynamics.format_negotiation_block("K", a, 0.0))

    def test_item_validation_on_doubled_tags(self):
        p = player(inv=[{"name": "Dried Meat"}])
        acts, notes = dynamics.validate_actions(["[ACTION: TAKE_ITEM: TAKE_ITEM: Moon Katana]"], {}, p)
        self.assertEqual(acts, [])
        acts, _ = dynamics.validate_actions(["[ACTION: TAKE_ITEM: TAKE_ITEM: Dried Meat]"], {}, p)
        self.assertEqual(len(acts), 1)

    def test_item_match_is_not_too_lenient(self):
        p = player(inv=[{"name": "Katana"}, {"name": "Dried Meat"}])
        acts, _ = dynamics.validate_actions(["[ACTION: TAKE_ITEM: Moon Katana]"], {}, p)
        self.assertEqual(acts, [])                       # owning a plain Katana does not grant a Moon Katana
        p2 = player(inv=[{"name": "Moon Katana"}])
        acts, _ = dynamics.validate_actions(["[ACTION: TAKE_ITEM: katana]"], {}, p2)
        self.assertEqual(len(acts), 1)                   # a fragment of an owned name is fine

    def test_item_names_containing_verb_words_survive(self):
        self.assertEqual(dynamics.parse_tag("[ACTION: GIVE_ITEM: Leave Cloth]"), ("GIVE_ITEM", "Leave Cloth"))

    def test_faction_clamp_keeps_tag_shape(self):
        acts, _ = dynamics.validate_actions(["[ACTION: FACTION_RELATIONS: The Holy Nation: -90]"], {}, {})
        self.assertEqual(acts, ["[ACTION: FACTION_RELATIONS: The Holy Nation: -10]"])

    def test_ledger_reads_doubled_tags(self):
        d = {}
        dynamics.ledger_from_actions(d, ["[ACTION: TAKE_CATS: TAKE_CATS: 7000]"], "")
        self.assertEqual(d["Ledger"][0]["text"], "The player paid me 7000 cats.")


class LoreProgressTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        lore_progress._PATH = None
        lore_progress.init(CONFIG)
        lore_progress.use(self.tmp.name)

    def tearDown(self):
        self.tmp.cleanup()

    def test_flags_from_items_and_places_persist(self):
        ctx = {"inventory": [{"name": "CPU of Cat-Lon"}, {"name": "Dried Meat"}],
               "environment": {"town_name": "Pool of Obedience", "biome": "Grey Desert"}}
        got = lore_progress.update_from_context(ctx)
        self.assertIn("has_skeleton_cpu", got)
        self.assertIn("visited_obedience", got)
        lore_progress._PATH = None
        lore_progress.use(self.tmp.name)       # reload from disk
        self.assertIn("visited_obedience", lore_progress.snapshot()["flags"])
        with open(os.path.join(self.tmp.name, "seen_names.json")) as fh:
            seen = json.load(fh)
        self.assertIn("Dried Meat", seen["items"])
        self.assertIn("Grey Desert", seen["places"])

    def test_heard_counts_distinct_threads(self):
        lore_progress.note_heard("a")
        lore_progress.note_heard("a")
        lore_progress.note_heard("b")
        snap = lore_progress.snapshot()
        self.assertEqual(snap["distinct_heard"], 2)
        self.assertEqual(snap["heard"]["a"], 2)


class TierTests(unittest.TestCase):
    def setUp(self):
        voices.init(CONFIG)
        self.u = next(u for u in voices._UNDERCURRENTS if u["id"] == "obedience_price")

    def test_base_tier_without_progress(self):
        _, allude, idx = voices.resolve_tier(self.u, {"flags": set(), "heard": {}})
        self.assertEqual(idx, 0)
        self.assertEqual(allude, self.u["allude"])

    def test_deeper_tier_after_visiting(self):
        _, allude, idx = voices.resolve_tier(self.u, {"flags": {"visited_obedience"}, "heard": {}})
        self.assertEqual(idx, 1)
        self.assertIn("seen the place", allude)

    def test_convergence_note_appears_after_enough_threads(self):
        low = voices.build_undercurrent_block(self.u, {"flags": set(), "heard": {}, "distinct_heard": 1})
        high = voices.build_undercurrent_block(self.u, {"flags": set(), "heard": {}, "distinct_heard": 6})
        self.assertNotIn("PARTIAL truth", low)
        self.assertIn("PARTIAL truth", high)

    def test_every_deepen_tier_references_known_flags(self):
        with open(os.path.join(CONFIG, "lore_flags.json")) as f:
            known = {r["flag"] for r in json.load(f)["flags"]}
        for u in voices._UNDERCURRENTS:
            for tier in u.get("deepen", []):
                for fl in tier["needs"].get("flags_any", []) + tier["needs"].get("flags_all", []):
                    self.assertIn(fl, known, f"{u['id']} references unknown flag {fl}")


if __name__ == "__main__":
    unittest.main()

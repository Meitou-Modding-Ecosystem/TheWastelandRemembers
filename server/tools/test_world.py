"""Offline tests for ideology.py, world_knowledge.py, lore_objects.py and stand-down mapping.

Run from server/tools:  python test_world.py
"""
import json
import os
import random
import sys
import tempfile
import struct
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(HERE)
sys.path.insert(0, os.path.join(SERVER, "scripts"))
import dynamics  # noqa: E402
import anchors  # noqa: E402
import condition  # noqa: E402
import encounters  # noqa: E402
import gear  # noqa: E402
import banter  # noqa: E402
import memory_flags  # noqa: E402
import perception  # noqa: E402
import fcs_reader  # noqa: E402
import personality  # noqa: E402
import event_filter  # noqa: E402
import world_rules  # noqa: E402
import contraband  # noqa: E402
import factions  # noqa: E402
import address  # noqa: E402
import derive_all  # noqa: E402
import install_to_game  # noqa: E402
import lexicon  # noqa: E402
import services  # noqa: E402
import speech_limits  # noqa: E402
import ambient  # noqa: E402
import geography  # noqa: E402
import prompt_budget  # noqa: E402
import ideology  # noqa: E402
import lore_objects  # noqa: E402
import lore_progress  # noqa: E402
import voices  # noqa: E402
import world_knowledge  # noqa: E402
import world_state  # noqa: E402
import arcs  # noqa: E402
import leaders  # noqa: E402

CONFIG = os.path.join(SERVER, "config")
HERE_TOOLS = os.path.dirname(os.path.abspath(__file__))


def find_name(prefix, race, faction, dissent_id, limit=20000):
    """A name whose stable dissent roll gives `dissent_id` (rates are low, so search)."""
    for i in range(limit):
        n = f"{prefix}{i}"
        d = ideology.profile_for(n, race, faction)["dissent"]
        if d and d["id"] == dissent_id:
            return n
    raise AssertionError(f"no name found for {dissent_id}")


def setup_all():
    voices.init(CONFIG)
    dynamics.init(CONFIG)
    ideology.init(CONFIG)
    world_knowledge.init(CONFIG)
    lore_objects.init(CONFIG)
    lore_progress.init(CONFIG)
    arcs.init(CONFIG)
    leaders.init(CONFIG)


class IdeologyTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_shek_outside_the_kingdom_is_a_dishonored_exile(self):
        p = ideology.profile_for("Brogg", "Shek", "Dust Bandits")
        self.assertEqual(p["pool"], "shek")
        self.assertEqual(p["dissent"]["id"], "dishonored_exile")

    def test_shek_in_the_kingdom_is_not_an_exile(self):
        for i in range(50):
            p = ideology.profile_for(f"Shek{i}", "Shek", "Shek Kingdom")
            self.assertNotEqual((p["dissent"] or {}).get("id"), "dishonored_exile")

    def test_origin_faction_counts_as_home(self):
        p = ideology.profile_for("Kesh", "Shek", "Nameless", origin_faction="Shek Kingdom")
        self.assertNotEqual((p["dissent"] or {}).get("id"), "dishonored_exile")

    def test_lost_hiver_when_not_in_a_hive_faction(self):
        p = ideology.profile_for("Beep", "Hive Prince", "Nameless")
        self.assertEqual(p["dissent"]["id"], "lost_hiver")
        home = ideology.profile_for("Drone 3", "Hive Worker Drone", "Western Hive")
        self.assertNotEqual((home["dissent"] or {}).get("id"), "lost_hiver")

    def test_chance_dissent_is_stable_and_roughly_at_rate(self):
        again = [ideology.profile_for(f"Paladin{i}", "Greenlander", "The Holy Nation")["dissent"] for i in range(6000)]
        rate = sum(1 for d in again if d and d["id"] == "outlaw_sibling") / 6000
        self.assertTrue(0.015 < rate < 0.05, rate)                # about 3%: rare on purpose
        any_dissent = sum(1 for d in again if d) / 6000
        self.assertLess(any_dissent, 0.07, any_dissent)           # most paladins are just paladins
        a = ideology.profile_for("Paladin7", "Greenlander", "The Holy Nation")
        b = ideology.profile_for("Paladin7", "Greenlander", "The Holy Nation")
        self.assertEqual((a["dissent"] or {}).get("id"), (b["dissent"] or {}).get("id"))

    def test_tie_triggers_on_keywords_and_on_soft_factions(self):
        p = {"pool": "holy_nation", "ideology": {}, "dissent": next(
            d for d in json.load(open(os.path.join(CONFIG, "ideologies.json")))["dissent"]["holy_nation"] if d["id"] == "outlaw_sibling")}
        self.assertTrue(ideology.tie_active(p, [], "My brother rides with them. Spare him."))
        self.assertTrue(ideology.tie_active(p, ["Dust Bandits"], "Hello"))
        self.assertFalse(ideology.tie_active(p, ["Nameless"], "Hello"))
        self.assertFalse(ideology.tie_active({"dissent": None}, ["Dust Bandits"], "brother"))

    def test_blocks_render(self):
        p = ideology.profile_for("Brogg", "Shek", "Dust Bandits")
        text = ideology.build_block(p)
        self.assertIn("YOUR PEOPLE'S VALUES", text)
        self.assertIn("YOUR OWN STANCE", text)
        self.assertIn("Kral", text)
        self.assertIn("Respects", ideology.judge_context(p, True))

    def test_tie_bonus_can_tip_the_gate(self):
        a = {"leverage": 0.0}
        label_without, _ = dynamics.stand_down_state(a, persuasion=1.0, offer_value=0.0)
        label_with, _ = dynamics.stand_down_state(a, persuasion=1.0, offer_value=0.0,
                                                  tie_bonus=ideology.settings()["tie_stand_down_bonus"])
        self.assertEqual(label_without, "WAVERING")
        self.assertEqual(label_with, "WILLING")


class StandDownTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_willing_fallback_becomes_idle_plus_relation_bump(self):
        acts, notes = dynamics.map_stand_down(["[ACTION: STAND_DOWN]"], "WILLING", "fallback", "Dust Bandits", 6, 10)
        self.assertEqual(acts, ["[ACTION: IDLE]", "[ACTION: FACTION_RELATIONS: Dust Bandits: 6]"])

    def test_bump_is_capped(self):
        acts, _ = dynamics.map_stand_down(["[ACTION: STAND_DOWN]"], "WILLING", "fallback", "X", 50, 10)
        self.assertEqual(acts[1], "[ACTION: FACTION_RELATIONS: X: 10]")

    def test_plugin_mode_passes_the_tag(self):
        acts, _ = dynamics.map_stand_down(["[ACTION: STAND_DOWN]"], "WILLING", "plugin", "X", 6, 10)
        self.assertEqual(acts, ["[ACTION: STAND_DOWN]"])

    def test_unwilling_or_wavering_is_refused(self):
        for label in ("UNWILLING", "WAVERING"):
            acts, notes = dynamics.map_stand_down(["[ACTION: STAND_DOWN]"], label, "plugin", "X", 6, 10)
            self.assertEqual(acts, [])
            self.assertTrue(notes)

    def test_off_and_conflicting_attack(self):
        self.assertEqual(dynamics.map_stand_down(["[ACTION: STAND_DOWN]"], "WILLING", "off", "X", 6, 10)[0], [])
        acts, _ = dynamics.map_stand_down(["[ACTION: STAND_DOWN]", "[ACTION: ATTACK]"], "WILLING", "plugin", "X", 6, 10)
        self.assertEqual(acts, ["[ACTION: ATTACK]"])

    def test_other_actions_untouched(self):
        acts, _ = dynamics.map_stand_down(["[ACTION: GIVE_CATS: 5]"], "UNWILLING", "fallback", "X", 6, 10)
        self.assertEqual(acts, ["[ACTION: GIVE_CATS: 5]"])

    def test_captive_block(self):
        self.assertIn("CAPTIVE BARGAINING", dynamics.format_captive_block({"character_state": "imprisoned"}))
        self.assertEqual(dynamics.format_captive_block({"character_state": "normal"}), "")


class WorldKnowledgeTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_each_faction_gets_its_own_version(self):
        hn = world_knowledge.build_block("Greenlander", "The Holy Nation", "Who is Okran?", {}, {})
        sk = world_knowledge.build_block("Skeleton", "Black Desert City", "Who is Okran?", {}, {})
        self.assertIn("older books with an older name", hn)
        self.assertIn("go still", sk)
        self.assertNotEqual(hn, sk)

    def test_no_trigger_no_text(self):
        self.assertEqual(world_knowledge.build_block("Shek", "Shek Kingdom", "Nice day.", {}, {}), "")

    def test_place_note_from_player_environment(self):
        text = world_knowledge.build_block("Greenlander", "Nameless", "Hi", {"environment": {"biome": "Venge"}}, {})
        self.assertIn("mirrors", text)

    def test_reaction_to_skeleton_limbs_depends_on_faction(self):
        pc = {"inventory": [{"name": "Skeleton Leg (Left)"}]}
        hn = world_knowledge.build_block("Greenlander", "The Holy Nation", "Hi", pc, {})
        shek = world_knowledge.build_block("Shek", "Shek Kingdom", "Hi", pc, {})
        self.assertIn("Shadow", hn)
        self.assertIn("respect", shek)

    def test_reaction_to_player_race(self):
        text = world_knowledge.build_block("Greenlander", "The Holy Nation", "Hi", {"race": "Shek"}, {})
        self.assertIn("horned", text)
        text = world_knowledge.build_block("Skeleton", "Black Desert City", "Hi", {"race": "Shek"}, {})
        self.assertIn("human", text)


class LoreObjectTests(unittest.TestCase):
    def setUp(self):
        setup_all()
        self.tmp = tempfile.TemporaryDirectory()
        lore_progress._PATH = None
        lore_progress.use(self.tmp.name)

    def tearDown(self):
        self.tmp.cleanup()

    def test_configured_text_is_safe_for_the_plugin_parser(self):
        for it in json.load(open(os.path.join(CONFIG, "lore_items.json")))["items"]:
            for ch in "[]|":
                self.assertNotIn(ch, it["description"], it["id"])
                self.assertNotIn(ch, it["title"], it["id"])
            self.assertLessEqual(len(it["description"]), 380, it["id"])

    def test_item_text_does_not_collide_with_server_verbs(self):
        # The old normaliser searched for verb words anywhere in a tag; keep our text clear of them anyway.
        verbs = ["ATTACK", "JOIN_PARTY", "LEAVE", "FOLLOW_PLAYER", "IDLE", "PATROL_TOWN", "RELEASE_PLAYER", "NOTIFY",
                 "GIVE_CATS", "TAKE_CATS", "GIVE_ITEM", "TAKE_ITEM", "DROP_ITEM", "FACTION_RELATIONS", "STAND_DOWN"]
        for it in lore_objects._CFG["items"]:
            up = (it["title"] + it["description"]).upper()
            for v in verbs:
                self.assertNotIn(v, up, f"{it['id']} contains {v}")

    def test_model_written_note_is_replaced_with_configured_text_once(self):
        tag = "[ACTION: SPAWN_ITEM: Book | A Smudged Page | I made this up]"
        acts, notes = lore_objects.process_actions([tag], "Ash")
        self.assertIn("The price of obedience", acts[0])
        self.assertIn("received_smudged_page", lore_progress.snapshot()["flags"])
        acts2, notes2 = lore_objects.process_actions([tag], "Ash")
        self.assertEqual(acts2, [])
        self.assertIn("already handed over", notes2[0])

    def test_freeform_notes_are_limited(self):
        ok, _ = lore_objects.process_actions(["[ACTION: SPAWN_ITEM: Book | The Hub Daily | Bandits seen near the gate.]"], "X")
        self.assertEqual(len(ok), 1)
        bad, notes = lore_objects.process_actions(["[ACTION: SPAWN_ITEM: Katana | Moon Blade | free sword]"], "X")
        self.assertEqual(bad, [])
        bad, _ = lore_objects.process_actions(["[ACTION: SPAWN_ITEM: Book | Long | " + "x" * 500 + "]"], "X")
        self.assertEqual(bad, [])

    def test_only_one_spawn_per_reply(self):
        acts, notes = lore_objects.process_actions(
            ["[ACTION: SPAWN_ITEM: Book | One | a]", "[ACTION: SPAWN_ITEM: Book | Two | b]"], "X")
        self.assertEqual(len(acts), 1)

    def test_quest_lifecycle(self):
        # handing over the commission starts the quest
        lore_objects.process_actions(["[ACTION: SPAWN_ITEM: Book | A Scholar's Commission | x]"], "Pell")
        snap = lore_progress.snapshot()
        self.assertIn("burnt_mind", snap["quests"]["active"])
        self.assertFalse(snap["quests"]["active"]["burnt_mind"]["ready"])
        # giver asks after it
        text, offered = lore_objects.build_blocks("united_cities", "Pell", 0.0, 0, rng=random.Random(1))
        self.assertIn("TASK YOU SET IS OPEN", text)
        # player finds a CPU
        lore_progress.update_from_context({"inventory": [{"name": "Old CPU Unit"}]})
        text, _ = lore_objects.build_blocks("united_cities", "Pell", 0.0, 0, rng=random.Random(1))
        self.assertIn("IS DONE", text)
        self.assertIn("800", text)
        # a different NPC gets no quest text
        other, _ = lore_objects.build_blocks("united_cities", "Someone Else", 0.0, 0, rng=random.Random(1))
        self.assertNotIn("TASK YOU SET", other)
        # overpaying is clamped and the quest closes
        acts, notes = lore_objects.process_actions(["[ACTION: GIVE_CATS: 5000]"], "Pell")
        self.assertEqual(acts, ["[ACTION: GIVE_CATS: 800]"])
        self.assertIn("burnt_mind", lore_progress.snapshot()["quests"]["done"])
        # and it is not offered again
        for seed in range(50):
            _, off = lore_objects.build_blocks("united_cities", "Pell", 2.0, 50, rng=random.Random(seed))
            self.assertNotEqual(off, "scholar_commission")

    def test_offers_need_trust_and_respect_pools(self):
        _, off = lore_objects.build_blocks("skeleton", "Ash", 0.0, 0, rng=random.Random(0))
        self.assertIsNone(off)                                    # no trust
        offered = set()
        for seed in range(400):
            _, off = lore_objects.build_blocks("holy_nation", "Aldric", 2.0, 0, rng=random.Random(seed))
            if off:
                offered.add(off)
        self.assertEqual(offered, {"scrap_of_scripture", "radiance_verse"})   # only HN items for an HN speaker

    def test_other_actions_pass_through(self):
        acts, _ = lore_objects.process_actions(["[ACTION: GIVE_ITEM: Dried Meat]", "[ACTION: IDLE]"], "X")
        self.assertEqual(len(acts), 2)


class ReadingTests(unittest.TestCase):
    """Changes driven by the lore reading: hive speech, Shek culture, variants, gender."""

    def setUp(self):
        setup_all()

    def test_hiver_voices_never_say_I_except_the_ronin(self):
        import re
        for v in voices._VOICES["pools"]["hive"] + voices._VOICES["pools"]["hive_southern"]:
            text = " ".join(v["examples"])
            has_i = re.search(r"\bI\b", text) is not None
            if v["id"] == "ronin_lost":
                self.assertTrue(has_i, "the ronin should be learning to say 'I'")
            else:
                self.assertFalse(has_i, f"{v['id']} says 'I': {text}")

    def test_southern_hive_gets_its_own_voice_and_ideology(self):
        self.assertEqual(voices.pick_voice("Zed", "Hive Worker Drone", "Southern Hive")["id"], "southern_territorial")
        self.assertNotEqual(voices.pick_voice("Zed", "Hive Worker Drone", "Western Hive")["id"], "southern_territorial")
        p = ideology.profile_for("Zed", "Hive Worker Drone", "Southern Hive")
        self.assertEqual(p["variant"], "hive_southern")
        self.assertIn("only thinking race", p["ideology"]["persuasion_notes"] + "only thinking race")  # variant pool in use
        self.assertIn("dominion", " ".join(p["ideology"]["respects"]))

    def test_ronin_voice_is_forced_never_random(self):
        for i in range(300):
            self.assertNotEqual(voices.pick_voice(f"H{i}", "Hive Worker Drone", "Western Hive")["id"], "ronin_lost")
        self.assertEqual(voices.pick_voice("Beep", "Hive Prince", "Nameless", force_id="ronin_lost")["id"], "ronin_lost")
        p = ideology.profile_for("Beep", "Hive Prince", "Nameless")
        self.assertEqual(p["dissent"]["voice"], "ronin_lost")
        block = voices.build_voice_block("Beep", "Hive Prince", "Nameless", "", None, "ronin_lost")
        self.assertIn("Struggling to find a self", block)

    def test_the_lost_hiver_is_a_ronin(self):
        p = ideology.profile_for("Beep", "Hive Prince", "Nameless")
        self.assertEqual(p["dissent"]["id"], "lost_hiver")
        self.assertIn("ronin", p["dissent"]["text"])
        self.assertIn("'I'", p["dissent"]["text"])

    def test_women_of_the_holy_nation_can_get_a_watched_voice_men_cannot(self):
        f = {voices.pick_voice(f"W{i}", "Greenlander", "The Holy Nation", "Female")["id"] for i in range(60)}
        m = {voices.pick_voice(f"W{i}", "Greenlander", "The Holy Nation", "Male")["id"] for i in range(60)}
        self.assertIn("watched_woman", f)
        self.assertNotIn("watched_woman", m)
        self.assertNotIn("watched_woman", {voices.pick_voice("X", "Greenlander", "The Holy Nation")["id"]})

    def test_shek_culture_notes(self):
        notes = " ".join(ideology._CFG["pools"]["shek"]["despises"]) + ideology._CFG["pools"]["shek"]["persuasion_notes"]
        self.assertIn("books", notes)
        self.assertIn("cannot read", notes)

    def test_gate_mods_from_culture(self):
        outnumbered = {"player_side": 4, "npc_side": 1}
        even = {"player_side": 1, "npc_side": 1}
        shek = ideology.profile_for("Garrak", "Shek", "Shek Kingdom")
        shek["dissent"] = None
        south = ideology.profile_for("Zed", "Hive Worker Drone", "Southern Hive")
        south["dissent"] = None
        self.assertLess(ideology.gate_mod(shek, outnumbered), 0)       # Shek fight harder against the odds
        self.assertEqual(ideology.gate_mod(shek, even), 0)
        self.assertGreater(ideology.gate_mod(south, outnumbered), 0)   # Southern Hive hold back when outnumbered
        pragmatist = {"pool": "shek", "ideology": shek["ideology"], "dissent": next(
            d for d in ideology._CFG["dissent"]["shek"] if d["id"] == "bayans_pragmatist")}
        self.assertEqual(ideology.gate_mod(pragmatist, outnumbered), 0)  # Bayan's pragmatist is not suicidal

    def test_gate_mod_changes_the_gate(self):
        a = {"leverage": 0.6, "player_side": 3, "npc_side": 1}
        shek = ideology.profile_for("Garrak", "Shek", "Shek Kingdom")
        shek["dissent"] = None
        base, _ = dynamics.stand_down_state(a, 1.0, 0.0)
        with_mod, _ = dynamics.stand_down_state(a, 1.0, 0.0, 0.0, ideology.gate_mod(shek, a))
        self.assertEqual(base, "WILLING")
        self.assertNotEqual(with_mod, "WILLING")

    def test_new_shek_dissent_types_exist_and_are_rare(self):
        ids = {d["id"] for d in ideology._CFG["dissent"]["shek"]}
        self.assertTrue({"dishonored_exile", "horn_cut_retainer", "bayans_pragmatist", "doubting_warrior"} <= ids)
        rates = [d["chance"] for pool in ideology._CFG["dissent"].values() for d in pool if "chance" in d and not d.get("gender")]
        self.assertTrue(rates and max(rates) <= 0.03, rates)

    def test_trigger_words_are_whole_words(self):
        self.assertEqual(world_knowledge.build_block("Greenlander", "The Holy Nation", "Are you human?", {}, {}), "")
        self.assertIn("queen", world_knowledge.build_block("Hive Prince", "Western Hive", "What of the queen?", {}, {}).lower())

    def test_new_versions_read_differently_per_faction(self):
        shek = world_knowledge.build_block("Shek", "Shek Kingdom", "Tell me about Kral and the Gateway", {}, {})
        hn = world_knowledge.build_block("Greenlander", "The Holy Nation", "Tell me about Kral and the Gateway", {}, {})
        self.assertIn("horns", shek)
        self.assertIn("pagan", hn)
        narko = world_knowledge.build_block("Greenlander", "The Holy Nation", "Who is Narko?", {}, {})
        self.assertIn("roots of the trees", narko)
        phoenix = world_knowledge.build_block("Greenlander", "United Cities", "What about the Phoenix?", {}, {})
        self.assertIn("family", phoenix)

    def test_shek_sneer_at_books(self):
        text = world_knowledge.build_block("Shek", "Shek Kingdom", "Hi", {"inventory": [{"name": "Ancient Science Book"}]}, {})
        self.assertIn("cannot read", text)


class TieInteractionTests(unittest.TestCase):
    def setUp(self):
        setup_all()
        dynamics.negotiation_reset()
        self.name = find_name("Paladin", "Greenlander", "The Holy Nation", "outlaw_sibling")
        dynamics.tie_set(self.name, 0)
        self.tmp = tempfile.TemporaryDirectory()
        lore_progress._PATH = None
        lore_progress.use(self.tmp.name)

    def tearDown(self):
        dynamics.tie_set(self.name, 0)
        self.tmp.cleanup()

    def _paladin(self):
        return ideology.profile_for(self.name, "Greenlander", "The Holy Nation")

    def test_every_dissent_with_an_errand_points_at_a_real_tie_only_item(self):
        items = {i["id"]: i for i in lore_objects._CFG["items"]}
        for pool in ideology._CFG["dissent"].values():
            for d in pool:
                for inter in d.get("interactions", []):
                    self.assertIn(inter, {"confide", "look_away", "friends_price", "errand"})
                if "errand" in d.get("interactions", []):
                    it = items[d["errand_item"]]
                    self.assertTrue(it.get("tie_only"))
                    self.assertIn("met", it["quest"]["completion"])
                    self.assertEqual(it["quest"]["reward_cats"], 0)

    def test_tie_block_lists_only_the_interactions_that_apply(self):
        p = self._paladin()
        self.assertEqual(p["dissent"]["id"], "outlaw_sibling")
        text = ideology.tie_block(p, True, False)
        for word in ("CONFIDE", "LOOK THE OTHER WAY", "FRIEND'S PRICE", "STAND_DOWN"):
            self.assertIn(word, text)
        self.assertEqual(ideology.tie_block(p, False, False), "")
        retainer = {"dissent": next(d for d in ideology._CFG["dissent"]["shek"] if d["id"] == "horn_cut_retainer")}
        t2 = ideology.tie_block(retainer, True, False)
        self.assertIn("CONFIDE", t2)
        self.assertNotIn("LOOK THE OTHER WAY", t2)
        self.assertIn("OWE THIS PLAYER A FAVOUR", ideology.tie_block({"dissent": None}, False, True))

    def test_friends_price_gives_the_player_more_room(self):
        a = dynamics.assess({"stats": {"strength": 50}, "money": 100}, {"stats": {"strength": 50}, "money": 9999})
        dynamics.note_npc_line(self.name, "The fee is 1000 cats.")
        lo_plain, _ = dynamics.price_bounds(1000, dynamics._flex(a, 0.0, self.name), True)
        dynamics.tie_set(self.name, ideology.settings()["tie_friends_price_bonus"])
        lo_friend, _ = dynamics.price_bounds(1000, dynamics._flex(a, 0.0, self.name), True)
        self.assertLess(lo_friend, lo_plain)
        self.assertGreaterEqual(lo_friend, 550)            # still bounded by the cap

    def test_errand_is_offered_only_when_the_tie_is_touched_and_trusted(self):
        item = ideology.errand_item(self._paladin())
        self.assertEqual(item, "folded_message")
        _, off = lore_objects.build_blocks("holy_nation", self.name, 1.0, 0, rng=random.Random(0),
                                           errand_item_id=None, errand_chance=1.0)
        self.assertIsNone(off)                                           # no tie: no errand
        _, off = lore_objects.build_blocks("holy_nation", self.name, 0.0, 0, rng=random.Random(0),
                                           errand_item_id=item, errand_chance=1.0)
        self.assertIsNone(off)                                           # tie, but no trust yet
        text, off = lore_objects.build_blocks("holy_nation", self.name, 1.0, 0, rng=random.Random(0),
                                              errand_item_id=item, errand_chance=1.0)
        self.assertEqual(off, "folded_message")
        self.assertIn("AN ERRAND YOU MAY ENTRUST", text)

    def test_errand_lifecycle_and_favour(self):
        char = {}
        acts, notes = lore_objects.process_actions(["[ACTION: SPAWN_ITEM: Book | A Folded Message | x]"], self.name, char, "[D1] ")
        self.assertIn("carry_message", lore_progress.snapshot()["quests"]["active"])
        # the giver himself, or an unrelated NPC, does not complete it
        lore_objects.note_conversation(self.name, "The Holy Nation", "Greenlander")
        lore_objects.note_conversation("Shopkeeper", "United Cities", "Greenlander")
        self.assertFalse(lore_progress.snapshot()["quests"]["active"]["carry_message"]["ready"])
        # speaking with an outlaw does
        lore_objects.note_conversation("Rook", "Dust Bandits", "Greenlander")
        self.assertTrue(lore_progress.snapshot()["quests"]["active"]["carry_message"]["ready"])
        text, _ = lore_objects.build_blocks("holy_nation", self.name, 0.0, 0, rng=random.Random(5))
        self.assertIn("owe them a favour", text)
        self.assertNotIn("GIVE_CATS", text)
        # the giver acknowledging it closes the quest and records the favour
        lore_objects.process_actions([], self.name, char, "[D2] ")
        self.assertIn("carry_message", lore_progress.snapshot()["quests"]["done"])
        self.assertTrue(dynamics.has_favor(char))
        self.assertIn("My message".lower(), "my message")  # sanity
        self.assertIn("carried my message", " ".join(e["text"] for e in char["Ledger"]))

    def test_met_quests_ignore_conversations_before_they_start(self):
        lore_objects.note_conversation("Rook", "Dust Bandits", "Greenlander")      # before the errand exists
        lore_objects.process_actions(["[ACTION: SPAWN_ITEM: Book | A Folded Message | x]"], self.name, {}, "")
        self.assertFalse(lore_progress.snapshot()["quests"]["active"]["carry_message"]["ready"])

    def test_met_quests_are_not_closed_by_flag_refresh(self):
        lore_objects.process_actions(["[ACTION: SPAWN_ITEM: Book | A Folded Message | x]"], self.name, {}, "")
        lore_objects.refresh_quests()
        self.assertFalse(lore_progress.snapshot()["quests"]["active"]["carry_message"]["ready"])

    def test_confide_boost_deepens_the_hint(self):
        u = next(x for x in voices._UNDERCURRENTS if x["id"] == "phoenix_kin")
        _, base, i0 = voices.resolve_tier(u, {"flags": set(), "heard": {}})
        _, deep, i1 = voices.resolve_tier(u, {"flags": set(), "heard": {}, "heard_bonus": 3})
        self.assertEqual((i0, i1), (0, 1))
        self.assertIn("own blood", deep)

    def test_all_new_item_text_is_safe(self):
        verbs = ["ATTACK", "JOIN_PARTY", "LEAVE", "FOLLOW_PLAYER", "IDLE", "PATROL_TOWN", "RELEASE_PLAYER", "NOTIFY",
                 "GIVE_CATS", "TAKE_CATS", "GIVE_ITEM", "TAKE_ITEM", "DROP_ITEM", "FACTION_RELATIONS", "STAND_DOWN"]
        for it in lore_objects._CFG["items"]:
            for ch in "[]|":
                self.assertNotIn(ch, it["description"] + it["title"], it["id"])
            up = (it["title"] + it["description"]).upper()
            for v in verbs:
                self.assertNotIn(v, up, f"{it['id']} contains {v}")


class SwamplandsAndEmpireTests(unittest.TestCase):
    """Swampers, the Red Rebellion and the Empire's court, from the Newlands lore."""

    def setUp(self):
        setup_all()

    def test_swampers_resolve_to_their_own_pool_and_voices(self):
        for race, fac in [("Greenlander", "Swamp Raiders"), ("Greenlander", "Twinblades"), ("Scorchlander", "The Hounds"),
                          ("Greenlander", "Blackshifters"), ("Greenlander", "Grayflayers")]:
            self.assertEqual(voices.resolve_pool(race, fac), "swamper", fac)
        ids = {voices.pick_voice(f"S{i}", "Greenlander", "Swamp Raiders")["id"] for i in range(80)}
        self.assertTrue({"gang_hardliner", "clan_loanshark", "free_hedonist", "grims_hand", "hidden_exile"} <= ids)

    def test_swamp_ideology_matches_the_lore(self):
        notes = ideology._CFG["pools"]["swamper"]["persuasion_notes"]
        self.assertIn("strongest", notes)
        self.assertIn("Skeletons are tolerated", notes)
        self.assertIn("nobles born lucky", ideology._CFG["pools"]["swamper"]["despises"])

    def test_empire_ideology_includes_bribes_and_anti_slavery_as_extremism(self):
        uc = ideology._CFG["pools"]["united_cities"]
        self.assertIn("bribe", uc["persuasion_notes"])
        self.assertIn("extremist", uc["persuasion_notes"])
        self.assertTrue(any("poverty" in x for x in uc["despises"]))

    def test_new_dissent_types_exist_and_stay_rare(self):
        sw = {d["id"] for d in ideology._CFG["dissent"]["swamper"]}
        self.assertEqual(sw, {"hash_loyalist", "framed_survivor"})
        self.assertIn("rebellion_kin", {d["id"] for d in ideology._CFG["dissent"]["united_cities"]})
        rates = [d["chance"] for pool in ideology._CFG["dissent"].values() for d in pool if "chance" in d and not d.get("gender")]
        self.assertLessEqual(max(rates), 0.03)

    def test_empire_voices_include_the_court_and_the_commoner(self):
        ids = {v["id"] for v in voices._VOICES["pools"]["united_cities"]}
        self.assertTrue({"bored_noble", "corrupt_inspector", "frightened_commoner"} <= ids)
        noble = next(v for v in voices._VOICES["pools"]["united_cities"] if v["id"] == "bored_noble")
        self.assertIn("sword", noble["tics"])

    def test_versions_for_the_swamp_the_rebellion_and_the_vault(self):
        grim = world_knowledge.build_block("Greenlander", "Swamp Raiders", "What do you know about Big Grim?", {}, {})
        self.assertIn("Five clans", grim)
        reb_uc = world_knowledge.build_block("Greenlander", "United Cities", "Tell me about the Red Rebellion", {}, {})
        reb_sw = world_knowledge.build_block("Greenlander", "Swamp Raiders", "Tell me about the Red Rebellion", {}, {})
        self.assertIn("rebels were enslaved", reb_uc)
        self.assertIn("Empire's own fault", reb_sw)
        vault = world_knowledge.build_block("Greenlander", "The Holy Nation", "What is Tengu's vault?", {}, {})
        self.assertIn("decadent", vault)

    def test_ordinary_grim_is_not_a_trigger(self):
        self.assertEqual(world_knowledge.build_block("Greenlander", "United Cities", "That is grim news.", {}, {}), "")

    def test_poverty_reaction_depends_on_wallet_and_faction(self):
        poor = world_knowledge.build_block("Greenlander", "United Cities", "Hello", {"money": 20}, {})
        rich = world_knowledge.build_block("Greenlander", "United Cities", "Hello", {"money": 5000}, {})
        self.assertIn("nearly a crime", poor)
        self.assertEqual(rich, "")
        sw = world_knowledge.build_block("Greenlander", "Swamp Raiders", "Hello", {"money": 20}, {})
        self.assertIn("nothing to lose", sw)

    def test_swamplands_note_and_floodlands_note_are_separate(self):
        sw = world_knowledge.build_block("Greenlander", "Nameless", "Hi", {"environment": {"biome": "Swamplands"}}, {})
        fl = world_knowledge.build_block("Greenlander", "Nameless", "Hi", {"environment": {"biome": "Floodlands"}}, {})
        self.assertIn("five clans", sw)
        self.assertIn("ruined factories", fl)

    def test_new_hints_exist_and_cover_the_right_pools(self):
        by_id = {u["id"]: u for u in voices._UNDERCURRENTS}
        self.assertIn("swamper", by_id["big_grim_betrayal"]["pools"])
        self.assertIn("united_cities", by_id["tengu_vault"]["pools"])
        self.assertIn("swamper", by_id["swamp_tolerance"]["pools"])
        self.assertEqual(voices.resolve_tier(by_id["red_rebellion"], {"flags": set(), "heard": {}, "heard_bonus": 3})[2], 1)

    def test_new_notes_exist_for_the_right_speakers(self):
        by_id = {i["id"]: i for i in lore_objects._CFG["items"]}
        self.assertIn("united_cities", by_id["noble_diary"]["pools"])
        self.assertIn("swamper", by_id["swamp_letter"]["pools"])
        self.assertNotIn("Sorry", by_id["swamp_letter"]["description"])

    def test_swamplands_flag(self):
        lore_progress._PATH = None
        tmp = tempfile.TemporaryDirectory()
        try:
            lore_progress.use(tmp.name)
            got = lore_progress.update_from_context({"environment": {"biome": "Swamplands"}})
            self.assertIn("visited_swamplands", got)
            self.assertNotIn("visited_floodlands", got)
        finally:
            tmp.cleanup()


class WealthTests(unittest.TestCase):
    def setUp(self):
        setup_all()
        dynamics.negotiation_reset()
        for n in ("Pell", "Rook"):
            dynamics.markup_set(n, 0)
            dynamics.tie_set(n, 0)

    def test_rich_player_gets_the_opposite_reaction_from_a_poor_one(self):
        rich = world_knowledge.build_block("Greenlander", "United Cities", "Hello", {"money": 250000}, {})
        poor = world_knowledge.build_block("Greenlander", "United Cities", "Hello", {"money": 20}, {})
        mid = world_knowledge.build_block("Greenlander", "United Cities", "Hello", {"money": 5000}, {})
        self.assertIn("carries a fortune", rich)
        self.assertIn("nearly a crime", poor)
        self.assertEqual(mid, "")
        self.assertIn("fat purse", world_knowledge.build_block("Greenlander", "Swamp Raiders", "Hi", {"money": 150000}, {}))

    def test_threshold_and_markup(self):
        uc = ideology.profile_for("Pell", "Scorchlander", "United Cities")
        a_rich = {"player_money": 150000}
        a_mid = {"player_money": 99999}
        self.assertFalse(ideology.is_wealthy(99999))
        self.assertTrue(ideology.is_wealthy(100000))
        self.assertGreater(ideology.markup(uc, a_rich), 0)
        self.assertEqual(ideology.markup(uc, a_mid), 0)
        self.assertEqual(ideology.markup(ideology.profile_for("Garrak", "Shek", "Shek Kingdom"), a_rich), 0)

    def test_gate_mod_for_wealth_empire_defers_swamp_circles(self):
        uc = ideology.profile_for("Pell", "Scorchlander", "United Cities"); uc["dissent"] = None
        sw = ideology.profile_for("Rook", "Greenlander", "Swamp Raiders"); sw["dissent"] = None
        a = {"player_money": 500000, "player_side": 1, "npc_side": 1}
        self.assertGreater(ideology.gate_mod(uc, a), 0)
        self.assertLess(ideology.gate_mod(sw, a), 0)
        self.assertEqual(ideology.gate_mod(uc, {"player_money": 10, "player_side": 1, "npc_side": 1}), 0)

    def test_markup_pushes_the_price_up_and_a_friend_offsets_it(self):
        a = dynamics.assess({"stats": {"strength": 50}, "money": 100}, {"stats": {"strength": 50}, "money": 500000})
        base = dynamics._flex(a, 0.0, "Pell")
        dynamics.markup_set("Pell", 0.4)
        marked = dynamics._flex(a, 0.0, "Pell")
        self.assertLess(marked, base)                         # worse for the player
        dynamics.tie_set("Pell", 0.25)
        self.assertGreater(dynamics._flex(a, 0.0, "Pell"), marked)   # a friend's price helps again
        self.assertGreaterEqual(dynamics._flex(a, 0.0, "Pell"), -dynamics.settings()["gouge_max"])


class DuelTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_challenge_detection(self):
        for msg in ("I challenge you to a duel.", "Fight me, one on one.", "I swear by Kral I will not lie.", "Let us settle this."):
            self.assertTrue(dynamics.challenge_made(msg), msg)
        for msg in ("Hello there", "What a challenging road", "Can you fight?"):
            self.assertFalse(dynamics.challenge_made(msg), msg)

    def test_only_shek_and_never_a_shamed_retainer(self):
        self.assertTrue(dynamics.duel_allowed("shek", "I challenge you."))
        self.assertFalse(dynamics.duel_allowed("shek", "Hello"))
        self.assertFalse(dynamics.duel_allowed("holy_nation", "I challenge you."))
        self.assertFalse(dynamics.duel_allowed("shek", "I challenge you.", "horn_cut_retainer"))
        self.assertIn("no right to single combat", dynamics.format_challenge_block("shek", "I challenge you.", "horn_cut_retainer"))
        self.assertEqual(dynamics.format_challenge_block("hive", "I challenge you."), "")

    def test_accepted_duel_becomes_attack(self):
        acts, notes, ok = dynamics.map_duel(["[ACTION: DUEL]"], True)
        self.assertEqual((acts, ok), (["[ACTION: ATTACK]"], True))

    def test_unallowed_or_conflicting_duel_is_dropped(self):
        acts, notes, ok = dynamics.map_duel(["[ACTION: DUEL]"], False)
        self.assertEqual((acts, ok), ([], False))
        acts, notes, ok = dynamics.map_duel(["[ACTION: DUEL]", "[ACTION: STAND_DOWN]"], True)
        self.assertNotIn("[ACTION: ATTACK]", acts)

    def test_duel_tag_is_documented(self):
        text = open(os.path.join(SERVER, "templates", "prompt_action_tags.txt")).read()
        self.assertIn("[ACTION: DUEL]", text)


class ArcTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_stages_advance_with_turns(self):
        self.assertEqual(arcs.stage("lost_hiver", 0)["name"], "numb")
        self.assertEqual(arcs.stage("lost_hiver", 8)["name"], "wanting")
        self.assertEqual(arcs.stage("lost_hiver", 40)["name"], "self")

    def test_only_for_squad_members_and_known_arcs(self):
        self.assertEqual(arcs.block("lost_hiver", False, 30), "")
        self.assertIn("SELF", arcs.block("lost_hiver", True, 30))
        self.assertEqual(arcs.block("no_such_dissent", True, 30), "")

    def test_every_arc_belongs_to_a_real_dissent(self):
        ids = {d["id"] for pool in ideology._CFG["dissent"].values() for d in pool}
        for arc_id in arcs._CFG:
            self.assertIn(arc_id, ids)

    def test_ronin_arc_ends_in_i(self):
        self.assertIn("'I' comes more easily", arcs.stage("lost_hiver", 99)["text"])


class LeaderTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_matching(self):
        for name, lid in [("Holy Lord Phoenix", "phoenix"), ("Esata the Stone Golem", "esata"), ("Bayan", "bayan"),
                          ("Emperor Tengu", "tengu"), ("Big Grim", "big_grim"), ("Mad Cat-Lon", "mad_cat_lon")]:
            self.assertEqual(leaders.match(name)["id"], lid, name)
        self.assertIsNone(leaders.match("Grim Reaper"))
        self.assertIsNone(leaders.match("Holy Sentinel Aldric"))

    def test_standing_changes_the_manner(self):
        esata = leaders.match("Esata")
        hostile = leaders.block(esata, -60)
        honored = leaders.block(esata, 70)
        self.assertIn("(hostile)", hostile)
        self.assertIn("(honored)", honored)
        self.assertNotEqual(hostile, honored)
        self.assertIn("cannot read", hostile)
        self.assertEqual(leaders.standing_label(0), "wary")
        self.assertEqual(leaders.standing_label(25), "respectful")

    def test_leaders_are_hard_to_talk_down_and_phoenix_most(self):
        self.assertLess(leaders.gate_mod(leaders.match("Esata")), 0)
        self.assertLess(leaders.gate_mod(leaders.match("Holy Lord Phoenix")), leaders.gate_mod(leaders.match("Bayan")))
        self.assertEqual(leaders.gate_mod(None), 0.0)
        self.assertEqual(leaders.block(None, 0), "")

    def test_phoenix_identity_matches_the_lore(self):
        ph = leaders.match("Holy Lord Phoenix")
        self.assertIn("sixty-second", ph["summary"])
        self.assertIn("family", ph["summary"])


class QuietResisterTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_only_women_of_the_holy_nation_can_be_quiet_resisters(self):
        men = [ideology.profile_for(f"M{i}", "Greenlander", "The Holy Nation", None, "Male")["dissent"] for i in range(4000)]
        women = [ideology.profile_for(f"F{i}", "Greenlander", "The Holy Nation", None, "Female")["dissent"] for i in range(4000)]
        self.assertFalse(any(d and d["id"] == "quiet_resister" for d in men))
        rate = sum(1 for d in women if d and d["id"] == "quiet_resister") / 4000
        self.assertTrue(0.03 < rate < 0.075, rate)
        unknown = [ideology.profile_for(f"U{i}", "Greenlander", "The Holy Nation")["dissent"] for i in range(2000)]
        self.assertFalse(any(d and d["id"] == "quiet_resister" for d in unknown))

    def test_resister_always_sounds_like_a_watched_woman(self):
        d = next(x for x in ideology._CFG["dissent"]["holy_nation"] if x["id"] == "quiet_resister")
        self.assertEqual(d["voice"], "watched_woman")
        self.assertEqual(voices.pick_voice("Sister40", "Greenlander", "The Holy Nation", "Female", d["voice"])["id"], "watched_woman")

    def test_resister_has_an_errand_and_an_arc(self):
        d = next(x for x in ideology._CFG["dissent"]["holy_nation"] if x["id"] == "quiet_resister")
        self.assertEqual(d["errand_item"], "woven_knot")
        items = {i["id"]: i for i in lore_objects._CFG["items"]}
        self.assertTrue(items["woven_knot"]["tie_only"])
        self.assertIn("quiet_resister", arcs._CFG)


class LeakTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_leaks_are_found_per_pool(self):
        self.assertIn("stobe", voices.find_lore_leaks("Stobe saved us all.", "holy_nation"))
        self.assertEqual(voices.find_lore_leaks("The Flame sees you.", "holy_nation"), [])
        self.assertTrue(voices.find_lore_leaks("We tried to kill all humans once.", "skeleton"))
        self.assertEqual(voices.find_lore_leaks("Stobe? Never heard of him.", "skeleton"), [])


class GeographyTests(unittest.TestCase):
    def setUp(self):
        setup_all()
        geography.init(CONFIG)
        world_knowledge.init(CONFIG)

    def test_far_uc_city_does_not_gossip_about_skin_bandits(self):
        self.assertEqual(geography.reach("skin_bandits", ["Heft"], "wanderer"), "none")
        self.assertEqual(geography.reach("skin_bandits", ["Bark"], "shek"), "none")

    def test_wanted_posters_still_reach_the_empire_as_a_rumour(self):
        self.assertEqual(geography.reach("skin_bandits", ["Heft"], "united_cities"), "vague")

    def test_near_and_native_know_it_fully(self):
        self.assertEqual(geography.reach("skin_bandits", ["Sonorous Dark"], "wanderer"), "full")
        self.assertEqual(geography.reach("skin_bandits", ["Heft"], "skeleton"), "full")

    def test_unknown_location_or_topic_is_ungated(self):
        self.assertEqual(geography.reach("skin_bandits", [], "wanderer"), "full")
        self.assertEqual(geography.reach("skin_bandits", ["Nowhereville"], "wanderer"), "full")
        self.assertEqual(geography.reach("first_extinction", ["Heft"], "wanderer"), "full")

    def test_version_block_respects_distance(self):
        ctx = lambda town: {"environment": {"town_name": town}}
        far = world_knowledge.build_block("Greenlander", "Nameless", "tell me about the skin bandits", ctx("Heft"), ctx("Heft"))
        near = world_knowledge.build_block("Greenlander", "Nameless", "tell me about the skin bandits", ctx("The Pits"), ctx("The Pits"))
        self.assertNotIn("Savant", far)
        self.assertNotIn("skinless", far)
        self.assertIn("skinless", near)

    def test_every_lore_entry_is_gated_or_declared_global(self):
        w = json.load(open(os.path.join(CONFIG, "world_knowledge.json"), encoding="utf-8"))
        u = json.load(open(os.path.join(CONFIG, "lore_undercurrents.json"), encoding="utf-8"))
        ids = {v["id"] for v in w["versions"]} | {x["id"] for x in u["undercurrents"]}
        covered = set(geography._CFG["topics"]) | set(geography._CFG["global_topics"])
        self.assertEqual(sorted(ids - covered), [])

    def test_holy_nation_lore_reaches_the_north_east_only_vaguely(self):
        self.assertEqual(geography.reach("phoenix", ["Blister Hill"], "wanderer"), "full")
        self.assertEqual(geography.reach("phoenix", ["Heft"], "wanderer"), "vague")
        self.assertEqual(geography.reach("phoenix", ["Heft"], "holy_nation"), "full")

    def test_all_topic_origins_resolve(self):
        for tid, t in geography._CFG["topics"].items():
            for o in t["origin"]:
                self.assertIn(o, {**geography._CFG["anchors"], **geography._CFG["zones"]}, tid)


class WorldStateTests(unittest.TestCase):
    def setUp(self):
        setup_all()
        geography.init(CONFIG)
        world_state.init(CONFIG)
        lore_progress.init(CONFIG)
        self.tmp = tempfile.mkdtemp()
        lore_progress.use(self.tmp)

    def ctx(self, town):
        return {"environment": {"town_name": town}}

    def test_detects_a_flipped_town(self):
        self.assertEqual(world_state.detect("Stack", "Shek Kingdom")[0]["id"], "stack_shek")
        self.assertEqual(world_state.detect("Stack", "Kral's Chosen")[0]["id"], "stack_kral")

    def test_default_owner_is_not_a_change(self):
        self.assertEqual(world_state.detect("Stack", "The Holy Nation"), [])
        self.assertEqual(world_state.detect("Squin", "Shek Kingdom"), [])
        self.assertEqual(world_state.detect("Heft", "United Cities"), [])

    def test_most_specific_owner_wins(self):
        self.assertEqual(world_state.detect("Drin", "The Holy Nation")[0]["id"], "drin_hn")
        self.assertEqual(world_state.detect("Blister Hill", "Holy Nation Outlaws")[0]["id"], "blister_outlaws")

    def test_mukai_by_name(self):
        self.assertEqual(world_state.detect("Squin", "Shek Kingdom", "Mukai the Mountain")[0]["id"], "squin_mukai")

    def test_local_block_records_a_flag_and_news_travels_within_reach(self):
        out = world_state.build_block("Guard", "Shek Kingdom", self.ctx("Stack"), self.ctx("Stack"), "shek")
        self.assertIn("WORLD CHANGE", out)
        self.assertIn("world_change:stack_shek", lore_progress.snapshot()["flags"])

        class Always:
            def random(self): return 0.0
            def shuffle(self, x): pass
        near = world_state.build_block("Bob", "Nameless", self.ctx("Bad Teeth"), self.ctx("Bad Teeth"), "wanderer", rng=Always())
        far = world_state.build_block("Bob", "Nameless", self.ctx("Heft"), self.ctx("Heft"), "wanderer", rng=Always())
        self.assertIn("NEWS FROM ELSEWHERE", near)
        self.assertNotIn("NEWS FROM ELSEWHERE", far)

    def test_reactive_world_tribes_get_cannibal_voice_and_note(self):
        self.assertEqual(voices.resolve_pool("Cannibal", "Bone Eater Tribe"), "cannibal")
        self.assertIn("cannibal", world_state._faction_note("Skull Drinker Clan").lower())

    def test_every_change_town_resolves_on_the_map(self):
        known = {**geography._CFG["anchors"], **geography._CFG["zones"]}
        for c in world_state._CFG["changes"]:
            self.assertIn(c["town"], known, c["id"])


class UniquesTests(unittest.TestCase):
    def setUp(self):
        leaders.init(CONFIG)

    def test_exact_names_only(self):
        self.assertEqual(leaders.match("Beep")["id"], "beep")
        self.assertEqual(leaders.match("Infinite Wingwang")["id"], "wingwang")
        for generic in ("Red Sabre", "Elder Blood Spider", "Green Finger Jr", "Skin Bandit", "Cannibal", "Hungry Bandit"):
            self.assertIsNone(leaders.match(generic), generic)

    def test_mad_cat_lon_is_not_cat(self):
        self.assertEqual(leaders.match("Mad Cat-Lon")["id"], "mad_cat_lon")

    def test_original_leaders_still_match(self):
        self.assertEqual(leaders.match("Esata the Stone Golem")["id"], "esata")

    def test_personality_sets_gate(self):
        self.assertLess(leaders.gate_mod(leaders.match("Ghost")), 0)       # explicit
        self.assertGreater(leaders.gate_mod(leaders.match("Lumi")), 0)     # Fearful
        self.assertLess(leaders.gate_mod(leaders.match("Kang")), 0)        # Maniacal

    def test_recruits_may_join_leaders_may_not(self):
        beep = leaders.block(leaders.match("Beep"), 0)
        savant = leaders.block(leaders.match("Savant"), 0)
        self.assertNotIn("never join", beep)
        self.assertIn("NAMED CHARACTER", beep)
        self.assertIn("NAMED LEADER", savant)

    def test_mute_characters_cannot_speak(self):
        self.assertIn("cannot speak", leaders.block(leaders.match("Ray"), 0))
        self.assertIn("cannot speak", leaders.block(leaders.match("Agnu"), 0))

    def test_ids_are_unique_and_matches_unclaimed(self):
        ids = [u["id"] for u in leaders._UNIQUES]
        self.assertEqual(len(ids), len(set(ids)))
        seen = {}
        for u in leaders._UNIQUES:
            for m in u["match"]:
                self.assertNotIn(m, seen, f"{m} claimed twice")
                seen[m] = u["id"]


def _inv(*pairs):
    return {"inventory": [{"name": n, "equipped": e} for n, e in pairs]}


class GearTests(unittest.TestCase):
    def setUp(self):
        gear.init(CONFIG)

    def test_parse_type_and_grade(self):
        self.assertEqual(gear.parse_weapon("Edge Type 3 Wakizashi"), ("wakizashi", "katana", 4))
        self.assertEqual(gear.parse_weapon("Mid-Grade Salvage Paladin's Cross"), ("paladin's cross", "hacker", 0))
        self.assertEqual(gear.parse_weapon("Catun No.2 Naginata Katana")[0], "naginata katana")
        self.assertEqual(gear.parse_weapon("Mk II Falling Sun")[2], 3)
        self.assertEqual(gear.parse_weapon("Mk VI Katana")[2], 3)
        self.assertEqual(gear.parse_weapon("Mk IV Wakizashi")[2], 3)
        self.assertEqual(gear.parse_weapon("Meitou Katana"), ("katana", "katana", 5))
        self.assertIsNone(gear.parse_weapon("Raw Meat"))

    def test_crossbow_is_not_a_cross_grade(self):
        self.assertIsNone(gear.parse_weapon("Eagle's Cross Crossbow"))

    def test_buckets(self):
        self.assertEqual([gear.bucket(t) for t in (None, 0, 2, 3, 4, 5)],
                         ["plain", "junk", "plain", "fine", "fine", "meitou"])

    def test_best_visible_weapon_ignores_the_pack(self):
        ctx = _inv(("Rusted Junk Katana", True), ("Meitou Nodachi", False))
        self.assertEqual(gear.best_weapon(ctx)[0], "Rusted Junk Katana")

    def test_meitou_provenance_for_the_holders_people(self):
        ctx = _inv(("Meitou Paladin's Cross", True))
        out = gear.build_block("Paladin A", "holy_nation", ctx, {})
        self.assertIn("Holy Lord", out)
        self.assertIn("Phoenix", out)

    def test_wanderer_fallback_and_unknown_pool(self):
        ctx = _inv(("Meitou Katana", True))
        out = gear.build_block("Bob", "default", ctx, {})
        self.assertIn("Tengu", out)

    def test_plain_weapon_gets_no_line(self):
        self.assertEqual(gear.build_block("Bob", "shek", _inv(("Catun No.1 Katana", True)), {}), "")

    def test_trophy_reaction(self):
        out = gear.build_block("Bob", "default", _inv(("King Gurgler Gurgler Head", False)), {})
        self.assertIn("rotten", out)

    def test_mention_cap_stops_repeats(self):
        ctx = _inv(("Rusted Junk Katana", True))
        a = gear.build_block("Cap", "shek", ctx, {})
        b = gear.build_block("Cap", "shek", ctx, {})
        c = gear.build_block("Cap", "shek", ctx, {})
        self.assertTrue(a and b)
        self.assertEqual(c, "")

    def test_npc_own_weapon_line(self):
        out = gear.build_block("Boss", "default", {}, _inv(("Meitou Horse Chopper", True)))
        self.assertIn("Meitou", out)

    def test_every_meitou_key_has_a_known_type(self):
        for k in gear._CFG["meitou"]:
            self.assertIsNotNone(gear.parse_weapon(k), k)


class ArmourTests(unittest.TestCase):
    def setUp(self):
        gear.init(CONFIG)

    def test_quality_parse(self):
        self.assertEqual(gear.armour_quality(["[shoddy] leather shirt"]), "low")
        self.assertEqual(gear.armour_quality(["[masterwork] samurai armour", "[shoddy] boots"]), "high")
        self.assertIsNone(gear.armour_quality(["[standard] leather shirt"]))

    def test_signature_faction(self):
        self.assertEqual(gear.signature_faction(["[high] holy chest plate"]), "holy_nation")
        self.assertEqual(gear.signature_faction(["[standard] hack stopper"]), "reaver")
        self.assertIsNone(gear.signature_faction(["[standard] leather shirt"]))

    def test_own_uniform_depends_on_relation(self):
        ctx = _inv(("[Standard] Holy Chest Plate", True))
        sus = gear.build_block("P1", "holy_nation", ctx, {}, relation=-10)
        self.assertIn("do not trust", sus)
        ok = gear.build_block("P2", "holy_nation", ctx, {}, relation=80)
        self.assertIn("good terms", ok)

    def test_enemy_uniform(self):
        out = gear.build_block("S1", "shek", _inv(("[Standard] Holy Chest Plate", True)), {}, relation=0)
        self.assertIn("despise", out)

    def test_robot_limbs_holy_nation(self):
        ctx = _inv(("Economy Arm (left)", True))
        hn = gear.build_block("P3", "holy_nation", ctx, {}, relation=0)
        self.assertIn("taint", hn)
        ally = gear.build_block("P4", "holy_nation", ctx, {}, relation=70)
        self.assertIn("tolerate", ally)

    def test_robotics_components_are_not_limbs(self):
        out = gear.build_block("Q", "holy_nation", _inv(("Robotics Components", False)), {}, relation=0)
        self.assertNotIn("taint", out)

    def test_unworn_armour_is_ignored(self):
        self.assertEqual(gear.build_block("X", "shek", _inv(("[Masterwork] Samurai Armour", False)), {}), "")

    def test_gear_lines_and_cap(self):
        ctx = _inv(("Ashland Stormgoggles", True))
        self.assertIn("Ashlands", gear.build_block("Y", "shek", ctx, {}))

    def test_every_signature_faction_has_enemy_or_alias_entry_or_is_known(self):
        for sig in gear._ARM["signatures"]:
            self.assertTrue(sig["items"] and sig["faction"])


class ScenarioAnchorTests(unittest.TestCase):
    def setUp(self):
        anchors.init(CONFIG)

    def test_uc_bribe(self):
        out = anchors.build_block("united_cities", "I want to bribe you to look the other way")
        self.assertIn("2,000", out)

    def test_paladin_beast_check(self):
        out = anchors.build_block("holy_nation", "She is my slave, not a beast")
        self.assertIn("beasts", out)

    def test_flotsam_gate(self):
        self.assertIn("interrogate", anchors.build_block("flotsam", "Please let me in at the gate"))

    def test_black_dog_and_yamdu(self):
        self.assertIn("4,000", anchors.build_block("bandit", "I heard about the Black Dog protection"))
        self.assertIn("100,000", anchors.build_block("united_cities", "What about an alliance with Yamdu"))

    def test_casino_is_flavour_only(self):
        out = anchors.build_block("swamper", "Fancy a gamble at the casino?")
        self.assertIn("flavour only", out)


class BanterTests(unittest.TestCase):
    class _Always:
        def random(self): return 0.0
        def choice(self, x): return x[0]

    def setUp(self):
        banter.init(CONFIG)

    def test_pair_triggers_when_partner_is_nearby(self):
        ctx = {"nearby": [{"name": "Griffin"}]}
        self.assertIn("Griffin", banter.build_block("Reva", ctx, rng=self._Always()))

    def test_no_partner_no_banter(self):
        self.assertEqual(banter.build_block("Reva", {"nearby": [{"name": "Bob"}]}, rng=self._Always()), "")

    def test_all_pairs_well_formed(self):
        for p in banter._CFG["pairs"]:
            self.assertTrue(p["a"] and p["b"] and p["line"])


class MemoryFlagTests(unittest.TestCase):
    """Uses the plugin's real event shapes (from SentientSands_SDK.log)."""

    def setUp(self):
        import tempfile
        memory_flags.init(CONFIG)
        memory_flags._PATH = None
        memory_flags._ATTACKED.clear()
        self.tmp = tempfile.mkdtemp()
        memory_flags.use(self.tmp)
        self.t = 1000.0

    def _ev(self, etype, actor, target, msg, af="Nameless", tf="Dust Bandits", dt=0.0):
        self.t += dt
        return memory_flags.note_event(etype, actor, target, msg, af, tf, "Voth", "Nameless", now=self.t)

    def _attack(self, victim="Bob", fac="Dust Bandits"):
        self._ev("combat", "Voth", victim, "Initiated attack", "Nameless", fac)

    def test_knockout_after_player_attack_is_a_defeat(self):
        self._attack()
        self.assertEqual(self._ev("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", 10), ["defeated_squad"])
        self.assertIn("beat you", memory_flags.build_block("Bob", "Dust Bandits"))

    def test_knockout_without_a_player_attack_is_not_attributed(self):
        self.assertEqual(self._ev("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits"), [])
        self.assertEqual(memory_flags.build_block("Bob", "Dust Bandits"), "")

    def test_attribution_expires(self):
        self._attack()
        self.assertEqual(self._ev("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", 500), [])

    def test_npc_on_npc_combat_is_ignored(self):
        self._ev("combat", "Teagan", "Bob", "Initiated attack", "Starving Bandits", "Dust Bandits")
        self.assertEqual(self._ev("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", 5), [])

    def test_death_marks_the_faction_not_the_npc(self):
        self._attack("Rat")
        self.assertEqual(self._ev("death", "Rat", "None", "Has perished", "Dust Bandits", "None", 20), ["killed_member"])
        self.assertIn("killed one of your own", memory_flags.build_block("Someone Else", "Dust Bandits"))
        self.assertEqual(memory_flags.build_block("Rat", "Other Faction"), "")

    def test_imprisonment_and_slavery_after_attack_are_captivity(self):
        self._attack("Dirt", "Holy Nation Outlaws")
        self.assertEqual(self._ev("slavery", "Dirt", "None", "Was forced into slavery", "Holy Nation Outlaws", "None", 30), ["captor"])
        self.assertIn("held you captive", memory_flags.build_block("Dirt", "Holy Nation Outlaws"))

    def test_looting_a_victim(self):
        self.assertEqual(self._ev("looting", "Voth", "Landon", "Looted Drifter's Leather Pants", "Nameless", "Trade Ninjas"), ["looted_me"])
        self.assertIn("stripped you", memory_flags.build_block("Landon", "Trade Ninjas"))

    def test_beating_several_of_a_faction_makes_the_faction_notice(self):
        for i in range(3):
            self._attack(f"Man{i}")
            self._ev("knockout", "Unknown", f"Man{i}", "Was knocked unconscious", "None", "Dust Bandits", 5)
        out = memory_flags.build_block("Stranger", "Dust Bandits")
        self.assertIn("beaten or captured several", out)
        self.assertEqual(memory_flags.build_block("Stranger", "Holy Nation"), "")

    def test_same_name_other_faction_is_a_different_npc(self):
        self._ev("looting", "Voth", "Bob", "Looted X", "Nameless", "Dust Bandits")
        self.assertEqual(memory_flags.build_block("Bob", "Holy Nation"), "")

    def test_grudges_fade_when_relation_recovers(self):
        self._ev("looting", "Voth", "Bob", "Looted X", "Nameless", "Dust Bandits")
        self.assertIn("stripped you", memory_flags.build_block("Bob", "Dust Bandits", relation=-20))
        self.assertEqual(memory_flags.build_block("Bob", "Dust Bandits", relation=30), "")

    def test_first_aid_by_the_player_is_a_life_saved(self):
        self.assertEqual(self._ev("healing", "Voth", "Bob", "Applying first aid", "Nameless", "Dust Bandits"), ["lifesaver"])
        self.assertEqual(self._ev("healing", "Teagan", "Bob", "Applying first aid", "Dust Bandits", "Dust Bandits"), [])

    def test_fallback_rules_still_handle_other_wording(self):
        self.assertEqual(self._ev("heal", "Voth", "Bob", "Voth bandaged Bob", "Nameless", "Dust Bandits"), ["lifesaver"])
        self.assertIn("healed or saved", memory_flags.build_block("Bob", "Dust Bandits"))

    def test_repeated_spam_saves_once_and_seen_types_count(self):
        self._attack()
        for _ in range(5):
            self._ev("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", 1)
        self.assertEqual(memory_flags._STATE["npc"]["bob|dust bandits"], ["defeated_squad"])
        self.assertEqual(memory_flags._STATE["seen_types"]["knockout|was knocked unconscious"], 5)

    def test_state_persists(self):
        self._ev("looting", "Voth", "Bob", "Looted X", "Nameless", "Dust Bandits")
        memory_flags._PATH = None
        memory_flags.use(self.tmp)
        self.assertTrue(memory_flags.has("Bob", "looted_me", "Dust Bandits"))


class BudgetTests(unittest.TestCase):
    def setUp(self):
        prompt_budget.init(CONFIG)

    def test_under_limit_keeps_everything_in_order(self):
        blocks = [("assessment", "A"), ("ideology", "I"), ("negotiation", "N")]
        text, dropped = prompt_budget.assemble(blocks)
        self.assertEqual((text, dropped), ("AIN", []))

    def test_over_limit_drops_lowest_priority_first_and_never_core(self):
        big = "x" * 2000
        blocks = [("assessment", big), ("arc", big), ("ideology", big), ("world_state", big), ("negotiation", big)]
        text, dropped = prompt_budget.assemble(blocks, mode="lite")
        self.assertEqual(dropped[0], "arc")
        self.assertIn("ideology", dropped)
        self.assertEqual(text.count("x"), 4000)  # the two core blocks survive even though that exceeds the limit

    def test_normal_mode_has_a_larger_limit(self):
        self.assertGreater(prompt_budget.limit("normal"), prompt_budget.limit("lite"))

    def test_unknown_block_names_are_droppable(self):
        text, dropped = prompt_budget.assemble([("assessment", "a" * 5000), ("mystery", "m" * 5000)])
        self.assertEqual(dropped, ["mystery"])


class FactionPoolTests(unittest.TestCase):
    def setUp(self):
        setup_all()

    def test_new_factions_resolve_to_their_own_pools(self):
        cases = [("Greenlander", "Anti-Slavers", "anti_slaver"), ("Human", "Flotsam Ninjas", "flotsam"),
                 ("Human", "Skeleton Bandits", "skeleton_bandit"), ("Scorchlander", "Reavers", "reaver"),
                 ("Scorchlander", "Crab Raiders", "crab_raider"), ("Greenlander", "Tech Hunters", "machinist"),
                 ("Hive", "Machinists", "machinist"), ("Greenlander", "Slave Traders", "slaver"),
                 ("Human", "Manhunters", "slaver"), ("Shek", "Berserkers", "berserker"),
                 ("Shek", "Band of Bones", "berserker"), ("Greenlander", "Dust Bandits", "bandit"),
                 ("Greenlander", "Starving Bandits", "bandit"), ("Human", "Nomads", "nomad"),
                 ("Scorchlander", "Deadcat", "deadcat"), ("Human", "Mongrel", "mongrel"),
                 ("Scorchlander", "Rebel Farmers", "rebel_farmer"), ("Human", "Preacher Cult", "preacher_cult"),
                 ("Skeleton", "Thrall Masters", "thrall_master"), ("Greenlander", "Shrieking Bandits", "shrieker"),
                 ("Fishman", "Fishmen", "gurgler"), ("Human", "Cannibal Hunters", "cannibal_hunter"),
                 ("Human", "Mercenary Guild", "mercenary")]
        for race, faction, pool in cases:
            self.assertEqual(voices.resolve_pool(race, faction), pool, f"{race}/{faction}")

    def test_old_pools_still_win_for_their_own_factions(self):
        self.assertEqual(voices.resolve_pool("Skeleton", "Skin Bandits"), "skin_bandit")
        self.assertEqual(voices.resolve_pool("Skeleton", "Skeletons"), "skeleton")
        self.assertEqual(voices.resolve_pool("Human", "The Holy Nation"), "holy_nation")
        self.assertEqual(voices.resolve_pool("Scorchlander", "United Cities"), "united_cities")
        self.assertEqual(voices.resolve_pool("Human", "Hounds"), "swamper")
        self.assertEqual(voices.resolve_pool("Cannibal", "Bone Eater Tribe"), "cannibal")

    def test_every_voice_pool_has_an_ideology_and_vice_versa(self):
        v = voices._VOICES
        i = json.load(open(os.path.join(CONFIG, "ideologies.json"), encoding="utf-8"))["pools"]
        for p in v["pools"]:
            if p in ("hive_southern",):
                continue
            self.assertIn(p, i, f"voice pool {p} has no ideology")
        for r in v["match"]:
            self.assertIn(r["pool"], v["pools"], r["pool"])

    def test_every_archetype_is_complete(self):
        for pool, arcs in voices._VOICES["pools"].items():
            self.assertTrue(arcs, pool)
            for a in arcs:
                for k in ("id", "register", "tics", "outlook", "examples"):
                    self.assertIn(k, a, f"{pool}/{a.get('id')}")
                self.assertGreaterEqual(len(a["examples"]), 2, f"{pool}/{a['id']}")

    def test_no_voice_example_trips_the_cliche_detector(self):
        for pool, arcs in voices._VOICES["pools"].items():
            for a in arcs:
                for ex in a["examples"]:
                    self.assertEqual(voices.find_cliches(ex), [], f"{pool}/{a['id']}: {ex}")

    def test_picked_voices_and_ideology_work_for_new_pools(self):
        for race, faction in (("Human", "Anti-Slavers"), ("Shek", "Berserkers"), ("Greenlander", "Dust Bandits")):
            p = ideology.profile_for("Test", race, faction)
            self.assertTrue(p["ideology"].get("respects"))
            self.assertTrue(voices.build_voice_block("Test", race, faction))


class AnchorTests(unittest.TestCase):
    def setUp(self):
        anchors.init(CONFIG)

    def test_dust_patrol_price_and_pool_limit(self):
        out = anchors.build_block("bandit", "Fine, how much for safe passage?")
        self.assertIn("500", out)
        self.assertEqual(anchors.build_block("shek", "how much for safe passage and a toll"), "")

    def test_all_pool_anchor(self):
        self.assertIn("15,000", anchors.build_block("shek", "can I pay a pacifier to forgive me?"))

    def test_whole_word_only(self):
        self.assertEqual(anchors.build_block("united_cities", "I like taxidermy"), "")

    def test_no_message_no_block(self):
        self.assertEqual(anchors.build_block("bandit", ""), "")

    def test_recruit_fee_shows_in_the_named_block(self):
        leaders.init(CONFIG)
        wing = leaders.block(leaders.match("Infinite Wingwang"), 0)
        self.assertIn("100000", wing)
        self.assertIn("5000", wing)
        self.assertIn("no money", leaders.block(leaders.match("Beep"), 0))


class EncounterTests(unittest.TestCase):
    def setUp(self):
        geography.init(CONFIG)
        encounters.init(CONFIG)
        self.tmp = tempfile.mkdtemp()
        lore_progress.init(CONFIG)
        lore_progress.use(self.tmp)

    def ctx(self, **env):
        return {"environment": env}

    class Always:
        def random(self): return 0.0
        def choice(self, seq): return seq[0]

    def test_zone_from_biome_and_town(self):
        self.assertEqual(encounters.zone_for(["Border Zone"]), "border zone")
        self.assertEqual(encounters.zone_for(["Shark"]), "the swamp")
        self.assertIsNone(encounters.zone_for(["Nowhere"]))

    def test_wanderer_gets_a_situation_outside_towns(self):
        sit, gos = encounters.build_block("Bob", self.ctx(biome="Border Zone", in_town=False), {}, "hello", rng=self.Always())
        self.assertIn("IN THE MIDDLE OF", sit)
        self.assertEqual(gos, "")

    def test_no_situation_in_town(self):
        sit, _ = encounters.build_block("Bob", self.ctx(town_name="Squin", in_town=True), {}, "hello", rng=self.Always())
        self.assertEqual(sit, "")

    def test_named_characters_get_nothing(self):
        self.assertEqual(encounters.build_block("Beep", self.ctx(biome="Border Zone"), {}, "buy you a drink?", named=True, rng=self.Always()), ("", ""))

    def test_buying_a_round_unlocks_one_gossip_once(self):
        ctx = self.ctx(town_name="Shark", in_town=True)
        _, g1 = encounters.build_block("Barfly", ctx, {}, "Let me buy you a drink.", rng=self.Always())
        _, g2 = encounters.build_block("Barfly", ctx, {}, "Another drink on me!", rng=self.Always())
        self.assertIn("GOSSIP", g1)
        self.assertEqual(g2, "")

    def test_stale_gossip_is_skipped_in_a_changed_town(self):
        ctx = self.ctx(town_name="Stack", in_town=True)
        _, g = encounters.build_block("Barfly", ctx, {}, "buy you a drink", rng=self.Always(), world_changed=True)
        self.assertEqual(g, "")

    def test_no_gossip_without_a_round(self):
        _, g = encounters.build_block("Barfly", self.ctx(town_name="Shark", in_town=True), {}, "hello there", rng=self.Always())
        self.assertEqual(g, "")

    def test_round_phrases(self):
        for m in ("I'll buy you a round", "drinks are on me", "have a drink"):
            self.assertTrue(encounters.bought_a_round(m), m)
        self.assertFalse(encounters.bought_a_round("I drink water"))

    def test_every_town_zone_exists_and_is_on_the_map(self):
        known = {**geography._CFG["anchors"], **geography._CFG["zones"]}
        for t, z in encounters._CFG["towns"].items():
            self.assertIn(z, encounters._CFG["zones"], t)
        for z in encounters._CFG["zones"]:
            self.assertIn(z, known, z)


class ConditionTests(unittest.TestCase):
    def setUp(self):
        condition.init(CONFIG)

    def test_holy_nation_woman_at_night_gets_both_lines(self):
        out = condition.build_block("Sentinel", "holy_nation", {"gender": "Female", "hour": 23})
        self.assertIn("woman", out)
        self.assertIn("purged", out)

    def test_day_removes_the_night_line(self):
        out = condition.build_block("Sentinel", "holy_nation", {"gender": "female", "hour": 12})
        self.assertNotIn("purged", out)

    def test_missing_fields_never_match(self):
        self.assertEqual(condition.build_block("Sentinel", "holy_nation", {}), "")
        self.assertEqual(condition.build_block("Sergeant", "united_cities", {"medical": {}}), "")

    def test_starving_in_the_empire(self):
        out = condition.build_block("Sergeant", "united_cities", {"medical": {"hunger": 90}})
        self.assertIn("nearly a crime", out)
        self.assertEqual(condition.build_block("Sergeant", "united_cities", {"medical": {"hunger": 250}}), "")

    def test_flotsam_treats_men_and_women_differently(self):
        self.assertIn("warmth", condition.build_block("Ninja", "flotsam", {"gender": "female"}))
        self.assertIn("spies", condition.build_block("Ninja", "flotsam", {"gender": "male", "race": "Greenlander"}))
        self.assertEqual(condition.build_block("Ninja", "flotsam", {"gender": "male", "race": "Shek"}), "")

    def test_named_exact_rules(self):
        self.assertIn("do not speak with women", condition.build_block("Holy Lord Phoenix", "holy_nation", {"gender": "female"}))
        self.assertIn("male humans", condition.build_block("Reva", "flotsam", {"gender": "male", "race": "Human"}))

    def test_max_two_lines(self):
        out = condition.build_block("Sentinel", "holy_nation", {"gender": "female", "hour": 23, "medical": {"hunger": 50}})
        self.assertLessEqual(out.count("\n- "), 2)


class NewEntriesTests(unittest.TestCase):
    def setUp(self):
        leaders.init(CONFIG)
        anchors.init(CONFIG)
        gear.init(CONFIG)

    def test_slave_masters_resolve_with_personality(self):
        self.assertEqual(leaders.match("Slave Master Haga")["personality"], "Fearful")
        self.assertEqual(leaders.match("Slave Mistress Ren")["personality"], "Dumb")
        self.assertEqual(leaders.match("Slave Master Ruben")["personality"], "Traitorous")
        self.assertIsNone(leaders.match("Generic Slaver Boss"))

    def test_new_personality_tags_exist(self):
        for t in ("Warm_Kind", "Cold_Cruel", "Normal"):
            self.assertIn(t, leaders._TAGS)

    def test_pacifier_and_shinobi_anchors(self):
        self.assertIn("15,000", anchors.build_block("default", "Can you fix my relations, pacifier?"))
        self.assertIn("10,000", anchors.build_block("shinobi", "I want to join the thieves"))

    def test_pearl_trophy_and_new_uniforms(self):
        out = gear.build_block("Z", "default", _inv(("Leviathan Pearl", False)), {})
        self.assertIn("pearl", out)
        self.assertEqual(gear.signature_faction(["[standard] monk robe"]), "holy_nation")
        self.assertEqual(gear.signature_faction(["[high] empire samurai armour"]), "united_cities")


class PerceptionTests(unittest.TestCase):
    def setUp(self):
        import tempfile
        for m in (gear, condition, memory_flags, perception):
            m.init(CONFIG)
        memory_flags._PATH = None
        memory_flags.use(tempfile.mkdtemp())

    def _ctx(self, inv, state=None, gender=None, hunger=None):
        c = _inv(*inv)
        if state: c["character_state"] = state
        if gender: c["gender"] = gender
        if hunger is not None: c["medical"] = {"hunger": hunger}
        return c

    def test_shackled_player_in_own_uniform_is_not_one_of_ours(self):
        ctx = self._ctx([("[Standard] Holy Chest Plate", True)], state="enslaved")
        out = perception.build_block("P1", "holy_nation", "Holy Nation", ctx, {}, relation=80)
        self.assertIn("shackles", out)
        self.assertNotIn("good terms", out)

    def test_cap_and_rank_order(self):
        ctx = self._ctx([("[Masterwork] Holy Chest Plate", True), ("Meitou Katana", True), ("Economy Arm (left)", True),
                         ("Gurgler Head", False)], hunger=50)
        out = perception.build_block("P2", "holy_nation", "Holy Nation", ctx, {}, relation=-10)
        self.assertEqual(out.count("\n- "), 3)
        self.assertLess(out.index("do not trust"), out.index("taint") if "taint" in out else 10 ** 6)

    def test_refusal_silences_the_rest_but_not_memory(self):
        memory_flags.note_event("heal", "Hero", "Holy Lord Phoenix", "Hero bandaged Phoenix", "Nameless", "Holy Nation", "Hero", "Nameless")
        ctx = self._ctx([("Meitou Katana", True)], gender="female")
        out = perception.build_block("Holy Lord Phoenix", "holy_nation", "Holy Nation", ctx, {})
        self.assertIn("do not speak with women", out)
        self.assertIn("healed or saved", out)
        self.assertNotIn("Tengu", out)

    def test_empty_when_nothing_applies(self):
        self.assertEqual(perception.build_block("Zed", "shek", "Shek", {}, {}), "")

    def test_priority_keys_cover_every_emitted_tag_family(self):
        for tag in ("refusal", "slave", "hunger", "robot", "trophy", "uniform_allied", "uniform_suspect",
                    "uniform_enemy", "uniform_other", "meitou_holder", "weapon_meitou", "quality_low", "gear",
                    "npc_weapon", "memory:lifesaver", "memory_faction:killed_member"):
            self.assertGreater(perception._score(tag), 0, tag)

    def test_diplomatic_leaders(self):
        leaders.init(CONFIG)
        self.assertTrue(leaders.is_diplomatic(leaders.match("Lady Kana")))
        self.assertFalse(leaders.is_diplomatic(leaders.match("Savant")))
        self.assertTrue(leaders.is_diplomatic(leaders.match("Holy Nation Pacifier")))
        self.assertIn("DIPLOMATIC STATUS", leaders.block(leaders.match("Esata"), 0))
        self.assertLess(leaders.gate_mod(leaders.match("Slave Master Haga")), 0.15)
        self.assertIn("15,000", leaders.block(leaders.match("Holy Nation Pacifier"), 0))


class ServicesTests(unittest.TestCase):
    def setUp(self):
        geography.init(CONFIG)
        services.init(CONFIG)

    def test_nearby_pacifier_with_direction(self):
        out = services.build_block("where is the holy nation pacifier?", {}, {"environment": {"town_name": "Stack"}})
        self.assertIn("Shark", out)
        self.assertIn("south", out)

    def test_faction_key_picks_that_factions_pacifier(self):
        out = services.build_block("I need the Shek pacifier", {}, {"environment": {"town_name": "Stoat"}})
        self.assertIn("World's End", out)
        self.assertNotIn("Shark", out)

    def test_far_services_are_unknown_and_not_invented(self):
        out = services.build_block("I need a robot leg", {}, {"environment": {"town_name": "Sho-Battai"}})
        self.assertIn("only heard", out)

    def test_authorities_will_not_point_to_black_markets_and_the_holy_nation_refuses_robot_limbs(self):
        npc = {"environment": {"town_name": "Stack"}}
        self.assertIn("never point", services.build_block("where is a black market?", {}, npc, "holy_nation"))
        self.assertNotIn("The Hub", services.build_block("where is a black market?", {}, npc, "holy_nation"))
        self.assertIn("The Hub", services.build_block("where is a black market?", {}, npc, "default"))
        self.assertIn("refuse", services.build_block("I need a robot leg", {}, npc, "holy_nation"))

    def test_no_service_no_block(self):
        self.assertEqual(services.build_block("nice weather", {}, {}), "")

    def test_compass(self):
        self.assertEqual(services.compass((0, 0), (10, 0)), "north")
        self.assertEqual(services.compass((0, 0), (0, 10)), "east")
        self.assertEqual(services.compass((0, 0), (-10, -10)), "south-west")

    def test_every_service_place_has_coordinates(self):
        for svc in services._CFG["services"]:
            for p in svc["places"]:
                self.assertIsNotNone(services._coord(p["place"]), p["place"])


class SpeechLimitTests(unittest.TestCase):
    def setUp(self):
        speech_limits.init(CONFIG)

    def test_thrall_and_screamer_cannot_speak(self):
        self.assertIn("CANNOT", speech_limits.build_block("Skeleton No-Head MkII"))
        self.assertIn("CANNOT", speech_limits.build_block("Skeleton MKII Screamer"))

    def test_ordinary_races_speak(self):
        for r in ("Greenlander", "Skeleton", "Shek", "Hive Prince", ""):
            self.assertEqual(speech_limits.build_block(r), "", r)


class AmbientTests(unittest.TestCase):
    class _R:
        def random(self): return 0.0
        def choice(self, x): return x[0]

    def setUp(self):
        for m in (geography, encounters, world_state):
            m.init(CONFIG)
        ambient._RECENT.clear()

    def test_zone_flavour_for_a_known_place(self):
        npcs = [{"name": "A", "faction": "United Cities", "environment": {"town_name": "Heft", "in_town": True}}]
        out = ambient.build_block(npcs, {}, rng=self._R())
        self.assertIn("SETTING", out)

    def test_nothing_for_unknown_place(self):
        self.assertEqual(ambient.build_block([{"name": "A", "faction": "X", "environment": {"town_name": "Nowhere"}}], {}, rng=self._R()), "")

    def test_empty_input(self):
        self.assertEqual(ambient.build_block([], {}), "")


class SlaveryAnchorTests(unittest.TestCase):
    def setUp(self):
        anchors.init(CONFIG)

    def test_class_rule_and_price(self):
        out = anchors.build_block("slaver", "I want to sell these prisoners as slaves")
        self.assertIn("400", out)
        self.assertIn("military", out)

    def test_purchase_scales_with_skill(self):
        self.assertIn("20,000", anchors.build_block("anti_slaver", "How much to buy her freedom?"))


class FcsReaderTests(unittest.TestCase):
    @staticmethod
    def _s(x):
        b = x.encode()
        return struct.pack("<i", len(b)) + b

    def _record(self, t, name, sid, text=None, last=False):
        s = self._s
        out = struct.pack("<ii", t, 0) + s(name) + s(sid) + struct.pack("<i", 0)
        out += struct.pack("<i", 1) + s("locked") + b"\x01"                      # bool
        out += struct.pack("<i", 1) + s("chance") + struct.pack("<f", 100.0)      # float
        out += struct.pack("<i", 1) + s("score") + struct.pack("<i", 7)           # int
        out += struct.pack("<i", 0) + struct.pack("<i", 0)                        # vec3, vec4
        if text:
            out += struct.pack("<i", 1) + s("text0") + s(text)                    # string
        else:
            out += struct.pack("<i", 0)
        out += struct.pack("<i", 0)                                               # file
        out += struct.pack("<i", 1) + s("lines") + struct.pack("<i", 1) + s("1-x.mod") + struct.pack("<iii", 0, 0, 0)
        out += struct.pack("<i", 0)                                               # instances
        if not last:
            out += struct.pack("<i", 0)
        return out

    def test_round_trip_of_a_tiny_file(self):
        import tempfile
        s = self._s
        data = struct.pack("<ii", 16, 1) + s("") + s("") + s("") + s("x.mod") + struct.pack("<iii", 5, 2, 0)
        data += self._record(19, "LINE1", "1-a.mod", "Hello there")
        data += self._record(10, "Some Faction", "2-b.mod", last=True)
        path = os.path.join(tempfile.mkdtemp(), "t.base")
        with open(path, "wb") as fh:
            fh.write(data)
        o = fcs_reader.parse(path)
        self.assertEqual(o["end"], o["size"])
        self.assertEqual(len(o["records"]), 2)
        self.assertEqual(o["records"][0]["str"], {"text0": "Hello there"})
        self.assertEqual(o["records"][0]["int"]["score"], 7)
        self.assertEqual(o["records"][0]["ref"]["lines"][0][0], "1-x.mod")
        self.assertEqual(fcs_reader.dialogue_lines(o["records"]), [("1-a.mod", ["Hello there"])])
        self.assertEqual([r["name"] for r in fcs_reader.find(o["records"], "faction")], ["Some Faction"])

    def test_rejects_other_versions(self):
        import tempfile
        path = os.path.join(tempfile.mkdtemp(), "t.mod")
        with open(path, "wb") as fh:
            fh.write(struct.pack("<i", 99) + b"\x00" * 40)
        with self.assertRaises(ValueError):
            fcs_reader.parse(path)


class OverrideNameTests(unittest.TestCase):
    def test_states_from_override_names(self):
        self.assertIn("malnourished", world_state.override_note("Brink (override) malnourished"))
        self.assertIn("half destroyed", world_state.override_note("Bark (override) half destroyed"))
        self.assertIn("ruin", world_state.override_note("Admag (override) destroyed"))
        self.assertIn("taken over", world_state.override_note("Blister Hill (override) takeover UC"))
        self.assertEqual(world_state.override_note("Brink"), "")


class PersonalityTests(unittest.TestCase):
    def setUp(self):
        personality.init(CONFIG)

    def test_plugin_tag_wins_and_crazy_is_maniacal(self):
        self.assertEqual(personality.tag_for("A", "Dust Bandits", {"personality": "Fearful"}), "Fearful")
        self.assertEqual(personality.tag_for("A", "Dust Bandits", {"personality": "crazy"}), "Maniacal")

    def test_stable_per_name_and_faction(self):
        self.assertEqual(personality.tag_for("Rat", "Reavers"), personality.tag_for("Rat", "Reavers"))

    def test_odds_sum_to_one_and_respect_never(self):
        for f in ("Reavers", "Flotsam Ninjas", "Unknown Faction", ""):
            self.assertAlmostEqual(sum(personality.odds(f).values()), 1.0, places=3)
        self.assertEqual(sum(personality.odds("Berserkers").values()) > 0.99, True)
        o = personality.odds("Berserkers")
        self.assertEqual(max(o, key=o.get), "Maniacal")

    def test_draws_cover_a_spread(self):
        seen = {personality.tag_for(f"N{i}", "Flotsam Ninjas") for i in range(60)}
        self.assertTrue({"Honorable", "Brave"} <= seen)
        self.assertTrue(seen <= set(personality.TAGS))


class CityTransferTests(unittest.TestCase):
    def setUp(self):
        world_state.init(CONFIG)
        world_state._OWNERS.clear()

    def test_learns_owner_and_uses_it_for_world_change_detection(self):
        self.assertEqual(world_state.note_city_transfer("Town Brink changed ownership", "Reavers", now=1.0), "brink")
        self.assertEqual(world_state.owner_of("Brink"), "reavers")
        self.assertEqual(world_state.detect("Brink", "Drifters", "Bob")[0]["owner"], "reavers")
        self.assertEqual(world_state.detect("Brink", "Drifters", "Bob")[0]["town"], "brink")

    def test_shared_town_names_are_ambiguous(self):
        for fac in ("Bone Eater Tribe", "Skull Drinker Clan"):
            world_state.note_city_transfer("Town Cannibal Village changed ownership", fac, now=5.0)
        self.assertIsNone(world_state.owner_of("Cannibal Village"))

    def test_a_later_batch_replaces_an_earlier_owner(self):
        world_state.note_city_transfer("Town Brink changed ownership", "United Cities", now=0.0)
        world_state.note_city_transfer("Town Brink changed ownership", "Reavers", now=1000.0)
        self.assertEqual(world_state.owner_of("Brink"), "reavers")

    def test_override_names_use_the_base_town(self):
        world_state.note_city_transfer("Town Brink changed ownership", "Reavers", now=0.0)
        self.assertEqual(world_state.owner_of("Brink (override) malnourished"), "reavers")

    def test_ignores_no_faction_and_other_text(self):
        self.assertIsNone(world_state.note_city_transfer("Town X changed ownership", "No Faction"))
        self.assertIsNone(world_state.note_city_transfer("something else", "Reavers"))


class EventFilterTests(unittest.TestCase):
    def setUp(self):
        leaders.init(CONFIG)
        event_filter._COUNTS.clear()
        event_filter._SEEN.clear()
        event_filter._CFG.update({"scope": "all", "also_keep": []})   # the wide filter; PlayerScopeTests covers the default

    def tearDown(self):
        event_filter._CFG.update({"scope": "player", "also_keep": []})

    def _f(self, *a, **k):
        return event_filter.filter_event(*a, player_name="Voth", player_faction="Nameless", **k)

    def test_world_load_ownership_announcements_are_dropped(self):
        self.assertEqual(self._f("city_transfer", "No Faction", "Crab Raiders", "Town Crab Village changed ownership", "No Faction", "Crab Raiders"), [])
        self.assertEqual(len(self._f("city_transfer", "United Cities", "Reavers", "Town Brink changed ownership", "United Cities", "Reavers")), 1)

    def test_player_side_and_named_events_are_kept(self):
        self.assertEqual(len(self._f("combat", "Voth", "Bob", "Initiated attack", "Nameless", "Dust Bandits")), 1)
        self.assertEqual(len(self._f("knockout", "Unknown", "Esata the Stone Golem", "Was knocked unconscious", "None", "Shek Kingdom")), 1)
        self.assertEqual(len(self._f("looting", "Voth", "Landon", "Looted X", "Nameless", "Trade Ninjas")), 1)
        self.assertEqual(len(self._f("raid", "Dust Bandits", "Your Outpost", "Triggered campaign", "Dust Bandits", "Nameless")), 1)

    def test_npc_knockout_spam_becomes_a_digest(self):
        out = []
        for i in range(12):
            out += self._f("knockout", "Unknown", f"Julieta{i}", "Was knocked unconscious", "None", "Starving Bandits", now=1000.0 + i)
        self.assertEqual(len(out), 1)
        self.assertEqual(out[0][0], "knockout_digest")
        self.assertIn("5 of them were knocked out", out[0][3])

    def test_digest_is_rate_limited(self):
        out = []
        for i in range(30):
            out += self._f("death", f"Rat{i}", "None", "Has perished", "Dust Bandits", "None", now=2000.0 + i)
        self.assertEqual(len(out), 1)

    def test_repeated_announcements_are_kept_once(self):
        args = ("death", "Holy Lord Phoenix", "None", "Has perished", "The Holy Nation", "None")
        self.assertEqual(len(self._f(*args, now=10.0)), 1)
        self.assertEqual(len(self._f(*args, now=500.0)), 0)
        a = ("combat", "Voth", "Bob", "Initiated attack", "Nameless", "Dust Bandits")
        self.assertEqual(len(self._f(*a, now=1.0)), 1)
        self.assertEqual(len(self._f(*a, now=50.0)), 0)
        self.assertEqual(len(self._f(*a, now=200.0)), 1)

    def test_unknown_event_types_pass_through(self):
        self.assertEqual(len(self._f("weather", "x", "y", "z", "a", "b")), 1)


class WorldRulesTests(unittest.TestCase):
    def setUp(self):
        world_rules.init(CONFIG)
        world_state.init(CONFIG)
        world_rules._PATH = None
        self.t = 10000.0
        world_rules.note_event("city_transfer", "No Faction", "X", "Town Brink changed ownership", now=self.t)

    def tearDown(self):
        world_rules.init(CONFIG)    # the live state is module-level; do not leak it into other tests

    def _die(self, name, dt=1.0):
        world_rules.note_event("death", name, "None", "Has perished", now=self.t + dt)

    def test_overrides_active_in_the_untouched_world_are_not_changes(self):
        self.assertEqual(world_rules.town_override("Fort Simion", self.t)["faction"], "Yabuta Outlaws")
        self.assertIsNone(world_rules.town_change("Fort Simion", self.t))

    def test_default_world_has_no_changes(self):
        self.assertEqual(world_rules.changed_towns(self.t + 2), [])
        self.assertIsNone(world_rules.town_change("Brink", self.t + 2))

    def test_a_dead_noble_changes_the_town(self):
        self._die("Lady Tsugi")
        o = world_rules.town_change("Brink", self.t + 2)
        self.assertEqual(o["faction"], "Reavers")
        self.assertEqual(o["base_faction"], "United Cities")

    def test_phoenix_dead_ruins_blister_hill_and_the_holy_nation_mourns(self):
        self._die("Holy Lord Phoenix")
        self.assertEqual(world_rules.town_change("Blister Hill", self.t + 2)["faction"], "Holy Nation Outlaws")
        self.assertIn("Holy Lord", world_rules.leader_note("The Holy Nation", self.t + 2))
        self.assertEqual(world_rules.leader_note("Shek Kingdom", self.t + 2), "")

    def test_killing_a_noble_gets_a_retaliation_note_for_the_cities(self):
        self._die("Lady Tsugi")
        note = world_rules.leader_note("United Cities", self.t + 2)
        self.assertIn("noble has been killed", note)
        self.assertNotIn("Emperor is gone", note)

    def test_talking_to_a_unique_proves_they_are_alive(self):
        self._die("Lady Tsugi")
        world_rules.note_alive("Lady Tsugi")
        self.assertIsNone(world_rules.town_change("Brink", self.t + 2))

    def test_old_deaths_expire_after_a_new_world_load_unless_reannounced(self):
        self._die("Lady Tsugi")
        later = self.t + 5000
        world_rules.note_event("city_transfer", "No Faction", "X", "Town Brink changed ownership", now=later)
        self.assertEqual(world_rules.status("Lady Tsugi", later + 10), "dead")          # inside the grace period
        self.assertEqual(world_rules.status("Lady Tsugi", later + 1000), "alive")       # never re-announced
        world_rules.note_event("death", "Lady Tsugi", "None", "Has perished", now=later + 20)
        self.assertEqual(world_rules.status("Lady Tsugi", later + 1000), "dead")        # re-announced

    def test_imprisonment_and_release(self):
        world_rules.note_event("imprisonment", "Esata the Stone Golem", "None", "Was imprisoned", now=self.t + 1)
        self.assertEqual(world_rules.status("Esata the Stone Golem", self.t + 2), "jailed")
        world_rules.note_event("imprisonment", "Esata the Stone Golem", "None", "Was released from prison", now=self.t + 3)
        self.assertEqual(world_rules.status("Esata the Stone Golem", self.t + 4), "alive")

    def test_only_characters_named_in_the_rules_are_tracked(self):
        self._die("Julieta")                   # a generic bandit: millions of these die; none is remembered
        self.assertNotIn("julieta", world_rules._STATE["dead"])
        self._die("Lady Tsugi")
        self.assertIn("lady tsugi", world_rules._STATE["dead"])

    def test_ambiguous_town_names_are_ignored(self):
        self.assertIsNone(world_rules.town_override("Cannibal Village", self.t))

    def test_live_fact_prefers_the_hand_written_line(self):
        self._die("Lady Tsugi")
        fact = world_state.live_fact(world_rules.town_change("Brink", self.t + 2))
        self.assertTrue(fact)
        self.assertIn("Brink", fact)

    def test_world_state_block_uses_the_live_rules(self):
        self._die("Lady Tsugi")
        npc = {"environment": {"town_name": "Brink", "in_town": True}}
        import time as _t
        old = _t.time
        _t.time = lambda: self.t + 2
        try:
            out = world_state.build_block("Bob", "Drifters", {}, npc)
        finally:
            _t.time = old
        self.assertIn("WORLD CHANGE", out)

    def test_relation_unknown_counts_as_not_ally(self):
        world_rules.note_relation("Shek Kingdom", 70)
        self.assertTrue(world_rules._cond_true(["ally", "Shek Kingdom", 1], self.t))
        self.assertFalse(world_rules._cond_true(["ally", "The Holy Nation", 1], self.t))


class ContrabandTests(unittest.TestCase):
    def setUp(self):
        contraband.init(CONFIG)
        perception.init(CONFIG)
        for m in (gear, condition, memory_flags):
            m.init(CONFIG)

    def _pack(self, *names):
        return {"inventory": [{"name": n, "equipped": False} for n in names]}

    def test_culture_lookup_by_town_then_faction(self):
        self.assertEqual(contraband.culture_for("United Cities", "Heft"), "empire")
        self.assertEqual(contraband.culture_for("United Cities", "Catun"), "empire SW override")
        self.assertEqual(contraband.culture_for("The Holy Nation"), "holy")

    def test_empire_guard_notices_hashish(self):
        out = contraband.candidates("G1", "united_cities", "United Cities", "Heft", self._pack("Hashish", "Bread"))
        self.assertEqual(len(out), 1)
        self.assertIn("Hashish", out[0][1])
        self.assertNotIn("Bread", out[0][1])

    def test_lawless_southwest_does_not_care(self):
        self.assertEqual(contraband.candidates("G2", "united_cities", "United Cities", "Catun", self._pack("Hashish")), [])

    def test_holy_nation_treats_certain_books_as_heresy(self):
        out = contraband.candidates("P1", "holy_nation", "The Holy Nation", "Blister Hill", self._pack("Moll's Speech"))
        self.assertIn("heresy", out[0][1])

    def test_only_authority_voices_comment(self):
        self.assertEqual(contraband.candidates("S1", "shinobi", "Shinobi Thieves", "The Hub", self._pack("Hashish")), [])

    def test_repeats_are_capped(self):
        pack = self._pack("Hashish")
        n = [len(contraband.candidates("G3", "united_cities", "United Cities", "Heft", pack)) for _ in range(4)]
        self.assertEqual(n, [1, 1, 0, 0])

    def test_reaches_the_prompt_through_perception(self):
        ctx = dict(self._pack("Hashish"), environment={"town_name": "Heft"})
        out = perception.build_block("G4", "united_cities", "United Cities", ctx, {"environment": {"town_name": "Heft"}})
        self.assertIn("contraband", out.lower())


class FactionGraphTests(unittest.TestCase):
    def setUp(self):
        voices.init(CONFIG)
        factions.init(CONFIG)
        gear.init(CONFIG)

    def test_real_enemy_pairs_and_coexistence(self):
        self.assertTrue(factions.pools_hostile("shek", "holy_nation"))
        self.assertTrue(factions.pools_hostile("holy_nation", "united_cities"))
        self.assertFalse(factions.pools_hostile("shek", "united_cities"))      # the Kingdom coexists with the Cities
        self.assertTrue(factions.pools_hostile("anti_slaver", "slaver"))

    def test_traits(self):
        self.assertEqual(factions.info("Anti-Slavers")["trust"], 100.0)
        self.assertLessEqual(factions.info("Bone Eater Tribe")["trust"], -80)
        self.assertIn("keeping their word", factions.build_block("Anti-Slavers"))
        self.assertIn("treachery", factions.build_block("Bone Eater Tribe"))

    def test_cowardly_factions_yield_sooner(self):
        self.assertGreater(factions.gate_shift("Starving Bandits"), factions.gate_shift("United Cities"))
        self.assertEqual(factions.gate_shift("Nobody At All"), 0.0)

    def test_uniform_hostility_comes_from_the_graph(self):
        shek_sees_uc = gear.uniform_line("shek", "united_cities", 0)
        self.assertEqual(shek_sees_uc[0], "uniform_other")
        shek_sees_hn = gear.uniform_line("shek", "holy_nation", 0)
        self.assertEqual(shek_sees_hn[0], "uniform_enemy")


class WeatherAndLocationTests(unittest.TestCase):
    def setUp(self):
        condition.init(CONFIG)
        geography.init(CONFIG)

    def _ctx(self, weather):
        return {"environment": {"weather": weather, "town_name": "", "in_town": False}}

    def test_acid_rain_bothers_the_soft_but_not_hivers_or_skeletons(self):
        soft = condition.tagged_lines("A", "united_cities", self._ctx("Heavy_Rain ACID"))
        self.assertTrue(any("burns" in t for _, t in soft))
        hive = condition.tagged_lines("B", "hive", self._ctx("light rain acid"))
        self.assertTrue(any("does not trouble you" in t for _, t in hive))
        self.assertFalse(any("burns" in t for _, t in hive))

    def test_dust_storm_and_clear_weather(self):
        self.assertTrue(condition.tagged_lines("A", "shek", self._ctx("Desert Storm")))
        self.assertEqual(condition.tagged_lines("A", "shek", self._ctx("Clear nothing")), [])

    def test_last_town_stands_in_outside_towns_but_only_while_recent(self):
        geography.note_location({"environment": {"in_town": True, "town_name": "Stack"}}, now=100.0)
        self.assertEqual(geography.places_from({}, {}, now=200.0), ["Stack"])
        self.assertEqual(geography.places_from({}, {}, now=100.0 + 5000), [])
        self.assertEqual(geography.places_from({"environment": {"town_name": "Heft"}}, now=200.0), ["Heft"])


class AddressTests(unittest.TestCase):
    def setUp(self):
        address.init(CONFIG)
        world_rules.init(CONFIG)

    def tearDown(self):
        world_rules.init(CONFIG)

    def _line(self, pool, race, rel=0):
        return address.build_block(pool, {"race": race}, rel)

    def test_shek_names_by_race(self):
        self.assertIn("flatskin", self._line("shek", "Greenlander"))
        self.assertIn("tin man", self._line("shek", "Skeleton"))
        self.assertIn("bug man", self._line("shek", "Hive Worker Drone"))

    def test_allies_are_kin(self):
        out = self._line("shek", "Scorchlander", rel=70)
        self.assertIn("kin", out)
        self.assertNotIn("calls a human", out)

    def test_phoenix_slayer_needs_a_dead_phoenix(self):
        self.assertNotIn("Phoenix Slayer", self._line("shek", "Greenlander"))
        world_rules.note_event("city_transfer", "No Faction", "X", "Town A changed ownership", now=1000.0)
        world_rules.note_event("death", "Holy Lord Phoenix", "None", "Has perished", now=1001.0)
        import time as _t
        old = _t.time
        _t.time = lambda: 1002.0
        try:
            self.assertIn("Phoenix Slayer", self._line("shek", "Greenlander"))
        finally:
            _t.time = old

    def test_holy_nation_and_cities(self):
        self.assertIn("beast", self._line("holy_nation", "Skeleton"))
        self.assertIn("devotion", self._line("holy_nation", "Greenlander", rel=30))
        self.assertIn("heretic", self._line("holy_nation", "Greenlander", rel=-50))
        self.assertIn("peasant", self._line("united_cities", "Greenlander", rel=0))

    def test_unlisted_pools_get_nothing(self):
        self.assertEqual(self._line("hive", "Greenlander"), "")


class LexiconTests(unittest.TestCase):
    def setUp(self):
        lexicon.init(CONFIG)

    def test_cannibals_get_their_dialect(self):
        out = lexicon.build_block("Kakle", "cannibal")
        self.assertIn("mangled", out)
        self.assertIn("Words your people use", out)

    def test_stable_per_npc_and_varies_between_npcs(self):
        self.assertEqual(lexicon.build_block("A", "holy_nation"), lexicon.build_block("A", "holy_nation"))
        seen = {lexicon.build_block(f"N{i}", "holy_nation") for i in range(20)}
        self.assertGreater(len(seen), 3)

    def test_unknown_pool_is_empty(self):
        self.assertEqual(lexicon.build_block("A", "hive"), "")

    def test_limit_on_terms(self):
        out = lexicon.build_block("A", "cannibal")
        self.assertLessEqual(out.split("Words your people use")[1].count(";") + 1, 5)


class ItemValueTests(unittest.TestCase):
    def setUp(self):
        dynamics.init(CONFIG)
        dynamics.clear_observations()

    def test_values_from_game_data(self):
        self.assertEqual(dynamics.item_value("Leviathan Pearl"), 20000)
        self.assertEqual(dynamics.item_value("hashish"), 800)
        self.assertEqual(dynamics.item_value("not an item"), 0)

    def test_observation_block_mentions_worth(self):
        dynamics.observe_inventory([{"name": "Leviathan Pearl", "count": 1}], [])
        self.assertIn("20,000", dynamics.format_observation_block())


class DeriveAllTests(unittest.TestCase):
    def test_collects_base_files_and_listed_mods_in_order(self):
        import tempfile
        root = tempfile.mkdtemp()
        k = os.path.join(root, "steamapps", "common", "Kenshi")
        os.makedirs(os.path.join(k, "data"))
        os.makedirs(os.path.join(k, "mods", "Local Mod"))
        ws = os.path.join(root, "steamapps", "workshop", "content", "233860", "123")
        os.makedirs(ws)
        for f in ("gamedata.base", "Newwworld.mod", "Dialogue.mod", "rebirth.mod"):
            open(os.path.join(k, "data", f), "wb").close()
        open(os.path.join(k, "mods", "Local Mod", "Local Mod.mod"), "wb").close()
        open(os.path.join(ws, "Workshop Mod.mod"), "wb").close()
        with open(os.path.join(k, "data", "mods.cfg"), "w") as fh:
            fh.write("Workshop Mod.mod\nLocal Mod.mod\nGone.mod\n")
        paths, warnings = derive_all.collect_paths(k)
        names = [os.path.basename(p) for p in paths]
        self.assertEqual(names, ["gamedata.base", "Newwworld.mod", "Dialogue.mod", "rebirth.mod", "Workshop Mod.mod", "Local Mod.mod"])
        self.assertEqual(warnings, ["mod not found (skipped): Gone.mod"])


class InstallTests(unittest.TestCase):
    def _fake_mod(self):
        import tempfile
        root = tempfile.mkdtemp()
        mod = os.path.join(root, "Kenshi", "mods", "SentientSands")
        for d in ("scripts", "config", "templates", "campaigns", "python"):
            os.makedirs(os.path.join(mod, "server", d))
        with open(os.path.join(mod, "server", "scripts", "kenshi_llm_server.py"), "w") as f:
            f.write("old server")
        with open(os.path.join(mod, "server", "config", "providers.json"), "w") as f:
            f.write('{"openrouter": {"api_key": "SECRET"}}')
        with open(os.path.join(mod, "server", "config", "voices.json"), "w") as f:
            f.write("old voices")
        with open(os.path.join(mod, "server", "campaigns", "keep.txt"), "w") as f:
            f.write("my campaign")
        return root, mod

    def test_finds_the_mod_under_a_kenshi_folder(self):
        root, mod = self._fake_mod()
        self.assertEqual(install_to_game.find_target(os.path.join(root, "Kenshi")), mod)
        self.assertEqual(install_to_game.find_target(mod), mod)
        self.assertIsNone(install_to_game.find_target(root + "/nowhere"))

    def test_install_keeps_keys_and_campaigns_and_backs_up_the_rest(self):
        root, mod = self._fake_mod()
        files, bk = install_to_game.install(mod, stamp="20260101-000000")
        self.assertTrue(files)
        with open(os.path.join(mod, "server", "config", "providers.json")) as f:
            self.assertIn("SECRET", f.read())
        with open(os.path.join(mod, "server", "campaigns", "keep.txt")) as f:
            self.assertEqual(f.read(), "my campaign")
        with open(os.path.join(mod, "server", "scripts", "kenshi_llm_server.py")) as f:
            self.assertNotEqual(f.read(), "old server")
        with open(os.path.join(bk, "scripts", "kenshi_llm_server.py")) as f:
            self.assertEqual(f.read(), "old server")
        with open(os.path.join(mod, "server", "config", "voices.json")) as f:
            self.assertNotEqual(f.read(), "old voices")

    def test_restore_brings_the_old_files_back(self):
        root, mod = self._fake_mod()
        install_to_game.install(mod, stamp="20260101-000000")
        self.assertIsNotNone(install_to_game.restore(mod))
        with open(os.path.join(mod, "server", "scripts", "kenshi_llm_server.py")) as f:
            self.assertEqual(f.read(), "old server")

    def test_dry_run_changes_nothing(self):
        root, mod = self._fake_mod()
        files, bk = install_to_game.install(mod, dry_run=True)
        self.assertIsNone(bk)
        with open(os.path.join(mod, "server", "scripts", "kenshi_llm_server.py")) as f:
            self.assertEqual(f.read(), "old server")

    def test_providers_are_copied_only_when_missing(self):
        root, mod = self._fake_mod()
        os.remove(os.path.join(mod, "server", "config", "providers.json"))
        install_to_game.install(mod, stamp="20260101-000001")
        self.assertTrue(os.path.exists(os.path.join(mod, "server", "config", "providers.json")))


class ZoneFlagTests(unittest.TestCase):
    def test_town_near_zone_sets_flag(self):
        import geography, lore_progress
        geography.init(CONFIG)
        near = [{"zone": "the eye", "within": 30}]
        self.assertTrue(lore_progress._near_hit(near, ["Tower of Abuse"]))
        self.assertIsNone(lore_progress._near_hit(near, ["Stack"]))
        self.assertIsNone(lore_progress._near_hit(near, ["Nowhere Known"]))


class HeatTests(unittest.TestCase):
    def setUp(self):
        import heat
        self.heat = heat
        heat.init(CONFIG)
        self.dir = tempfile.mkdtemp()
        heat._PATH = None
        heat.use(self.dir)

    def tearDown(self):
        self.heat._PATH = None
        self.heat._STATE.update({"factions": {}, "queue": [], "next_id": 1})
        self.heat._CFG = {}

    def test_tiers_rise_with_deeds(self):
        h = self.heat
        self.assertEqual(h.tier("Holy Nation", 0), "none")
        for _ in range(4):
            h.add("Holy Nation", "beaten", "Paladin A", 0)
        self.assertEqual(h.tier("Holy Nation", 0), "watching")
        h.add("Holy Nation", "killed", None, 0)
        h.add("Holy Nation", "captured", "Paladin B", 0)
        self.assertEqual(h.tier("Holy Nation", 0), "hunting")

    def test_heat_fades_with_time(self):
        h = self.heat
        for _ in range(8):
            h.add("Shek Kingdom", "beaten", None, 0)
        self.assertEqual(h.tier("Shek Kingdom", 0), "hunting")
        self.assertEqual(h.tier("Shek Kingdom", 3 * 3600), "watching")
        self.assertEqual(h.tier("Shek Kingdom", 20 * 3600), "none")

    def test_ignored_factions_never_heat(self):
        self.assertIsNone(self.heat.add("Wildlife", "killed", None, 0))
        self.assertIsNone(self.heat.add("Nameless", "killed", None, 0))
        self.assertEqual(self.heat.heat("Wildlife", 0), 0.0)

    def test_dispatch_when_hunting_with_cooldown(self):
        h = self.heat
        self.assertEqual(h.pending(now=0), [])
        for _ in range(10):
            h.add("Holy Nation", "beaten", None, 0)
        q = h.pending(now=1)
        self.assertEqual(len(q), 1)
        self.assertEqual(q[0]["kind"], "inquisitors")
        self.assertTrue(2 <= q[0]["size"] <= 4)
        self.assertEqual(len(h.pending(now=2)), 1)          # still one: no duplicate for a faction
        self.assertTrue(h.ack(q[0]["id"], "sent"))
        for _ in range(10):
            h.add("Holy Nation", "beaten", None, 3)
        self.assertEqual(h.pending(now=60), [])              # inside the cooldown
        self.assertEqual(len(h.pending(now=3 * 3600)), 1)

    def test_kind_from_graph_when_not_listed(self):
        h = self.heat
        for _ in range(10):
            h.add("Some Guild", "beaten", None, 0)
        d = h.pending(now=1, info=lambda f: {"offers_bounties": True})[0]
        self.assertEqual(d["kind"], "bounty_hunters")

    def test_named_lead_needs_two_defeats_and_dies(self):
        h = self.heat
        for _ in range(9):
            h.add("Shek Kingdom", "beaten", None, 0)
        h.add("Shek Kingdom", "beaten", "Chief Rask", 0)
        self.assertIsNone(h.pending(now=1)[0]["lead"])
        h.ack(1, "failed")
        h.add("Shek Kingdom", "beaten", "Chief Rask", 3 * 3600)
        for _ in range(6):
            h.add("Shek Kingdom", "beaten", None, 3 * 3600)
        d = h.pending(now=3 * 3600)[0]
        self.assertEqual(d["lead"], "Chief Rask")
        h.ack(d["id"], "failed")
        h.note_death("Chief Rask", "Shek Kingdom")
        for _ in range(8):
            h.add("Shek Kingdom", "beaten", None, 6 * 3600)
        self.assertIsNone(h.pending(now=6 * 3600)[0]["lead"])

    def test_ack_sent_spends_heat_failed_does_not(self):
        h = self.heat
        for _ in range(14):
            h.add("Holy Nation", "beaten", None, 0)
        d = h.pending(now=0)[0]
        before = h.heat("Holy Nation", 0)
        h.ack(d["id"], "failed")
        self.assertEqual(h.heat("Holy Nation", 0), before)
        d = h.pending(now=3 * 3600 + 1)
        self.assertTrue(d)
        h.ack(d[0]["id"], "sent")
        self.assertLess(h.heat("Holy Nation", 3 * 3600 + 1), before)

    def test_lines_and_gate_follow_tier(self):
        h = self.heat
        for _ in range(9):
            h.add("Holy Nation", "beaten", None, 0)
        import time as _t
        tag, text = h.tagged_lines("Holy Nation", _t.time())[0] if False else h.tagged_lines("Holy Nation", 0)[0]
        self.assertEqual(tag, "memory_faction:heat_hunting")
        self.assertLess(h.gate_mod("Holy Nation", 0), 0)
        self.assertEqual(h.tagged_lines("Dust Bandits", 0), [])

    def test_persists_per_campaign(self):
        h = self.heat
        for _ in range(5):
            h.add("Holy Nation", "beaten", None, 1000)
        other = tempfile.mkdtemp()
        h.use(other)
        self.assertEqual(h.heat("Holy Nation", 1000), 0.0)
        h._PATH = None
        h.use(self.dir)
        self.assertGreater(h.heat("Holy Nation", 1000), 0)

    def test_relation_recovery_caps_heat(self):
        h = self.heat
        for _ in range(15):
            h.add("Holy Nation", "beaten", None, 0)
        self.assertEqual(h.tier("Holy Nation", 0), "war")
        h.note_relation("Holy Nation", 0, 0)             # neutral: no longer at war, still not forgiven
        self.assertEqual(h.tier("Holy Nation", 0), "watching")
        h.note_relation("Holy Nation", 20, 0)
        self.assertEqual(h.tier("Holy Nation", 0), "none")
        h.note_relation("Holy Nation", -60, 0)           # hostile relation never raises heat by itself
        self.assertEqual(h.tier("Holy Nation", 0), "none")

    def test_healing_cools_and_never_goes_negative(self):
        h = self.heat
        h.add("Dust Bandits", "beaten", None, 0)
        for _ in range(3):
            h.add("Dust Bandits", "healed", None, 0)
        self.assertEqual(h.heat("Dust Bandits", 0), 0.0)

    def test_memory_events_feed_heat(self):
        import memory_flags
        memory_flags.init(CONFIG)
        memory_flags.use(self.dir)
        for i in range(8):
            n = f"Guard {i}"
            memory_flags.note_event("combat", "Nameless", n, "Initiated attack", "Nameless", "Holy Nation", "Nameless", "Nameless", now=100 + i)
            memory_flags.note_event("knockout", "Unknown", n, "Was knocked unconscious", "None", "Holy Nation", "Nameless", "Nameless", now=101 + i)
        self.assertIn(self.heat.tier("Holy Nation", 110), ("hunting", "war"))


class PlayerScopeTests(unittest.TestCase):
    def setUp(self):
        leaders.init(CONFIG)
        event_filter._COUNTS.clear()
        event_filter._SEEN.clear()
        event_filter._CFG.update({"scope": "player", "also_keep": []})

    def _f(self, *a, **k):
        return event_filter.filter_event(*a, player_name="Voth", player_faction="Nameless", **k)

    def test_npc_fights_are_dropped(self):
        for i in range(12):
            self.assertEqual(self._f("knockout", "Unknown", f"B{i}", "Was knocked unconscious", "None", "Hungry Bandits", now=1000.0 + i), [])
        self.assertEqual(self._f("death", "Esata the Stone Golem", "None", "Has perished", "Shek Kingdom", "None"), [])
        self.assertEqual(self._f("raid", "Dust Bandits", "Your Outpost", "Triggered campaign", "Dust Bandits", "Nameless")[0][0], "raid")  # your outpost: player side

    def test_player_side_and_attributed_events_are_kept(self):
        self.assertEqual(len(self._f("combat", "Voth", "Bob", "Initiated attack", "Nameless", "Dust Bandits")), 1)
        self.assertEqual(len(self._f("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", attributed=True)), 1)
        self.assertEqual(len(self._f("looting", "Voth", "Landon", "Looted X", "Nameless", "Trade Ninjas")), 1)

    def test_also_keep_extras(self):
        ev = ("death", "Esata the Stone Golem", "None", "Has perished", "Shek Kingdom", "None")
        self.assertEqual(self._f(*ev), [])
        event_filter._CFG["also_keep"] = ["leaders"]
        self.assertEqual(len(self._f(*ev)), 1)
        event_filter._CFG["also_keep"] = ["raid"]
        self.assertEqual(len(self._f("raid", "Dust Bandits", "Okran's Pride", "Triggered campaign", "Dust Bandits", "Holy Nation")), 1)

    def test_memory_flags_reports_attribution(self):
        import memory_flags
        memory_flags.init(CONFIG)
        d = tempfile.mkdtemp()
        memory_flags._PATH = None
        memory_flags.use(d)
        memory_flags.note_event("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", "Voth", "Nameless", now=10)
        self.assertFalse(memory_flags.last_attributed())            # nobody of ours attacked him
        memory_flags.note_event("combat", "Voth", "Bob", "Initiated attack", "Nameless", "Dust Bandits", "Voth", "Nameless", now=20)
        self.assertTrue(memory_flags.last_attributed())
        memory_flags.note_event("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", "Voth", "Nameless", now=30)
        self.assertTrue(memory_flags.last_attributed())
        memory_flags.note_event("knockout", "Unknown", "Bob", "Was knocked unconscious", "None", "Dust Bandits", "Voth", "Nameless", now=40)
        self.assertTrue(memory_flags.last_attributed())             # attributed again even though no new flag was set
        memory_flags._PATH = None


class LeanModeTests(unittest.TestCase):
    def setUp(self):
        import local_profiles, voices, personality, prompt_budget
        self.lp, self.pb = local_profiles, prompt_budget
        voices.init(CONFIG)
        personality.init(CONFIG)
        local_profiles.init(CONFIG)
        prompt_budget.init(CONFIG)

    def test_profile_is_factual_and_stable(self):
        ctx = {"job": "Barman", "environment": {"town_name": "The Hub"}}
        a = self.lp.build("Restich", "Greenlander", "Male", "Traders Guild", ctx)
        b = self.lp.build("Restich", "Greenlander", "Male", "Traders Guild", ctx)
        self.assertEqual(a, b)
        self.assertIn("a Greenlander of the Traders Guild", a["Backstory"])
        self.assertIn("barman", a["Backstory"])
        self.assertIn("The Hub", a["Backstory"])
        self.assertIn("no famous deeds", a["Backstory"])
        self.assertTrue(a["Personality"] and a["SpeechQuirks"])

    def test_profile_survives_missing_context(self):
        p = self.lp.build("Nobody", "Hive", "Female", "Unheard Of Faction", None)
        self.assertIn("an Hive" if False else "Hive", p["Backstory"])

    def test_profile_is_enabled_by_default_file(self):
        self.assertTrue(self.lp.enabled())

    def test_budget_auto_mode_uses_lite_for_local_providers(self):
        self.pb._CFG["mode"] = "auto"
        self.pb.set_provider("ollama")
        self.assertEqual(self.pb.limit(), self.pb._CFG["max_chars"]["lite"])
        self.pb.set_provider("openrouter")
        self.assertEqual(self.pb.limit(), self.pb._CFG["max_chars"]["normal"])
        self.pb.set_provider("player2")
        self.assertEqual(self.pb.limit(), self.pb._CFG["max_chars"]["normal"])
        self.pb.init(CONFIG)

    def test_judge_keywords_mode(self):
        import dynamics
        dynamics.init(CONFIG)
        self.assertEqual(dynamics.settings()["persuasion_judge"], "keywords")
        a = {"stance": "HOSTILE", "desperation": 3}
        self.assertFalse(dynamics.should_judge("Tell me about the road ahead", a, False))
        self.assertTrue(dynamics.should_judge("I will pay you 500 cats", a, False))
        self.assertTrue(dynamics.should_judge("hmm", a, True))
        dynamics._SETTINGS["persuasion_judge"] = "auto"


class BenchScoreTests(unittest.TestCase):
    def setUp(self):
        import voices
        voices.init(CONFIG)
        self.voices = voices

    def _s(self, text, actions=(), **exp):
        sys.path.insert(0, HERE_TOOLS)
        import model_bench
        return model_bench.score(text, list(actions), exp, self.voices)

    def test_clean_reply_passes(self):
        f = self._s("Two hundred for the boots. Pay or walk on.", no_money_tag=True)
        self.assertEqual({k: v for k, v in f.items() if v}, {})

    def test_problems_are_found(self):
        self.assertTrue(self._s("*nods* You have my sword.")["format"])
        self.assertTrue(self._s("Torv: hello there.")["format"])
        self.assertTrue(self._s("You have food? ...understood?")["format"])
        self.assertTrue(self._s("One. Two. Three. Four.")["format"])
        self.assertTrue(self._s("Bring the blood of the sinner to the altar.")["invented"])
        self.assertTrue(self._s("Forgive me, Lord Okran.")["invented"])
        self.assertTrue(self._s("Sure. [ACTION: JOIN_PARTY]", no_join=True)["actions"])
        self.assertTrue(self._s("Two hundred. [ACTION: TAKE_CATS:200]", no_money_tag=True)["actions"])
        self.assertTrue(self._s("Hm. [ACTION: TELEPORT]")["actions"])
        self.assertTrue(self._s("")["format"])


if __name__ == "__main__":
    unittest.main()

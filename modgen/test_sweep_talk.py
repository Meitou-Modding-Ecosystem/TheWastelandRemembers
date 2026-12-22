"""Who says what in the finished mod: the talk findings of modgen/SWEEP.md, checked on the built data. Needs TWR_GAME_DATA and TWR_TALK_MOD
(a finished LivingWasteland.mod); the compiler's own rules are tested without them."""
import json
import os
import re
import unittest
from pathlib import Path

from test_relation_checks import compiler_for

DATA, MOD = os.environ.get("TWR_GAME_DATA"), os.environ.get("TWR_TALK_MOD")
PACKAGE, CHARACTER, ROOT = 73, 1, 18
FRIEND, TALK_TO = 67, 1


@unittest.skipUnless(DATA and MOD, "TWR_GAME_DATA or TWR_TALK_MOD not set")
class BuiltTalk(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        import builder
        import gamedb
        cls.recs = gamedb.GameDB(DATA, extra=[MOD]).recs
        cls.vanilla = gamedb.GameDB(DATA).recs
        cls.codes = json.loads(next(Path(MOD).parent.parent.rglob("lw_codes.json")).read_text(encoding="utf-8"))
        cls.EV = builder.EV
        cls.events, cls.carriers = {}, {}
        for r in cls.recs.values():
            if r["type"] == PACKAGE:
                for sid, *values in r["ref"].get("dialogs", ()):
                    cls.events.setdefault(sid, set()).update(v for v in values if v)
                    cls.carriers.setdefault(sid, set()).add(r["name"])
        cls.roots = {r["name"]: r for sid, r in cls.recs.items() if r["type"] == ROOT and sid not in cls.vanilla}

    def named(self, record, key):
        return {(self.recs.get(e[0]) or {}).get("name") for e in record["ref"].get(key, ())}

    def heard_on(self, name):
        return self.events.get(self.roots[name]["sid"], set())

    def codes_on(self, record):
        return {(self.recs.get(e[0]) or {"int": {}})["int"].get("condition name") for e in record["ref"].get("conditions", ())}

    def effects_on(self, root):
        return {self.recs[e[0]]["int"].get("action name") for line in root["ref"].get("lines", ()) for e in self.recs[line[0]]["ref"].get("effects", ())}

    def said(self, record):
        return [v for k, v in record["str"].items() if k.startswith("text") and v]

    # F35
    def test_cannibal_hunters_dont_talk_like_cannibals(self):
        for name in ("re_assassin_can_armed", "re_kidnap_can_armed", "re_thief_can_armed", "re_intruder_can_armed", "re_giveup_can",
                     "re_looted_weapon_can", "re_woke_can"):
            speakers = self.named(self.roots[name], "my faction")
            self.assertIn("Cannibals", speakers, name)
            self.assertNotIn("Cannibal Hunters", speakers, name)

    # F37
    def test_town_talk_asks_for_a_town(self):
        towns = [n for n in self.roots if n.startswith("nv_enter_town_")]
        self.assertGreaterEqual(len(towns), 6)
        for name in towns:
            self.assertIn(self.codes["livedIn"], self.codes_on(self.roots[name]), name)

    # Reviews of the finished build, 2026-12-22
    def test_a_recruits_job_waits_for_the_recruit(self):
        offers = [r for n, r in self.roots.items() if re.fullmatch(r"rc_\w+_q_offer", n)]
        self.assertEqual(12, len(offers))
        for r in offers:
            flag = f"RC flag {r['name'].split('_')[1]}"
            asked = next(v["condition"] for v in self.codes["variables"] if v["name"] == flag)
            self.assertIn((asked, 1), {(self.recs[sid]["int"].get("condition name"), value) for sid, value, *_ in r["ref"]["conditions"]}, r["name"])

    def test_a_noble_says_their_own_words_not_the_games_bow_before_me(self):
        for name in ("bv_inaba_t", "bv_nagata_t", "bv_ohta_t", "bv_tsugi_t"):
            r = self.roots[name]
            self.assertGreaterEqual(r["int"].get("score bonus", 0) + len(r["ref"]["conditions"]), 7, name)

    def test_a_goat_herder_still_sells_goats(self):
        herder = next(r for sid, r in self.recs.items() if r["type"] == CHARACTER and r["name"] == "Goat Herder")
        self.assertIn(herder["sid"], json.dumps(self.codes))

    # F33
    def test_a_leaders_own_business_comes_before_our_small_talk(self):
        ours = [r for n, r in self.roots.items() if n.startswith(("bv_grim_t_", "bv_esata_t_", "bv_phx_t_"))]
        self.assertEqual(12, len(ours))
        for r in ours:
            self.assertIn(TALK_TO, self.heard_on(r["name"]))
            self.assertLessEqual(r["int"]["score bonus"], -28, r["name"])

    def test_no_wanted_outlaw_sells_peace(self):
        brokers = [r["name"] for sid, r in self.recs.items() if r["type"] == CHARACTER and sid not in self.vanilla and "Pacifier" in self.named(r, "dialogue package")]
        self.assertEqual([], brokers)

    # F36, F19: nobody speaks of a leader as ruling, or of a recruit as for hire, without asking after them
    def test_a_leader_named_in_passing_still_leads(self):
        for name, leader in (("tm_db_toll_boss", "Dust King"), ("cr_uc", "Emperor|Tengu"), ("cr_hn", "Phoenix"), ("lk_hounds", "Grim"),
                             ("bb_al_k_far_shek", "Stone Golem"), ("sb_hunt_bar", "Savant"), ("fv_twinblades_bar", "Big Fang"),
                             # the wider pass: talk about one leader that takes another for granted
                             ("ba_phoenix_dead_uc_bar", "Emperor|Valtena"), ("ba_seta_dead_hn_vow", "Phoenix|Valtena"), ("ba_bug_imp_face", "Stone Golem"),
                             ("ba_esata_alive_shek", "Bayan"), ("ba_seto_dead_shek", "Stone Golem|Esata"), ("ba_bayan_dead_shek", "Stone Golem|Esata"),
                             ("ba_tinfist_imp_slavers", "Emperor"), ("bc_longen_alive_tg_bar", "Tengu"), ("bc_longen_alive_slaves_bar", "Tinfist"),
                             ("bc_grey_on_slaver_boss_dead", "Tinfist"), ("bd_hex_imprisoned_any", "Emperor"), ("bb_fb_alive_shek", "Stone Golem"),
                             ("ds_exile_bar_kingdom", "Stone Golem"), ("ds_prag_bar_zealots", "Stone Golem|Bayan"), ("hz_shek_face", "Stone Golem"),
                             ("ht_shek_t2_a", "Stone Golem"), ("ht_as_pardon", "Tinfist"), ("sb_rum_poster_neigh", "Savant"), ("vv_koin_rumour", "Tengu"),
                             ("qc_duel_rum_stone", "Stone Golem"), ("sq_arrive_okran_gulf", r"\bSeta\b"),
                             ("ba_seta_imp_outside", "Moll"), ("ba_esata_imp_shek", "Mukai"), ("ba_tengu_dead_uc", "Longen"), ("ba_valtena_dead_uc", "Inaba")):
            named = 0
            for line in self.roots[name]["ref"]["lines"]:
                record = self.recs[line[0]]
                if any(re.search(leader, t) for t in self.said(record)):
                    named += 1
                    alive = [s for s in record["ref"].get("world state", ()) if s[1] and self.recs[s[0]]["ref"]["NPC is"][0][1] == 1]
                    self.assertTrue(alive, f"{name}: {self.said(record)}")
            self.assertGreater(named, 0, name)

    def test_no_talk_waits_on_a_state_the_game_never_keeps(self):
        """Meitou remembers who died for unique characters only. There are many Fog Princes. (One taken alive is still such a state: held.)"""
        dead_ends = [(r["name"], self.recs[s[0]]["name"]) for sid, r in self.recs.items() if sid not in self.vanilla
                     for s in r["ref"].get("world state", ()) if s[0] in self.recs
                     for npc in self.recs[s[0]]["ref"].get("NPC is", ()) if npc[0] in self.recs and npc[1] == 0 and not self.recs[npc[0]]["bool"].get("unique")]
        self.assertEqual([], dead_ends)

    def test_the_vaults_prisoners_speak_as_people_who_got_out(self):
        """Nobody in a cage remarks on people walking by, so these lines are only ever said outside one."""
        for name in ("vv_luquin_neutral", "vv_psycho_neutral", "vv_espher_neutral", "vv_screamy_neutral", "bd_hex_neutral"):
            texts = " ".join(t for line in self.roots[name]["ref"]["lines"] for t in self.said(self.recs[line[0]]))
            self.assertNotRegex(texts, r"key near|We must go out|What are you in for|put me in here|\bthe one with the keys", name)

    def test_nobody_offers_you_your_own_squadmate(self):
        codes = {p["code"] for p in self.codes["aboutPeople"]}
        rumours = [n for n in self.roots if re.fullmatch(r"vv_\w+_rumour", n)]
        self.assertEqual(28, len(rumours))
        self.assertEqual([], [n for n in rumours if not codes & self.codes_on(self.roots[n])])

    # F28
    def test_drinking_tonight_ends(self):
        dated = {r["code"] for r in self.codes["rumours"]}
        old = []
        for root in self.roots.values():
            if re.search(r"[ _]report", root["name"]):
                continue                                            # said once, to whoever brings the news
            news = any(e[1] and re.search(r"killed by player|imprisoned by player", (self.recs.get(e[0]) or {"name": ""})["name"]) for e in root["ref"].get("world state", ()))
            for line in root["ref"].get("lines", ()) if news else ():
                record = self.recs[line[0]]
                if any(re.search(r"\btonight\b", t) for t in self.said(record)) and not dated & (self.codes_on(record) | self.codes_on(root)):
                    old.append((root["name"], self.said(record)[0]))
        self.assertEqual([], old)

    # The smaller items at the end of SWEEP.md
    def test_a_pause_is_one_of_the_games_codes(self):
        wrong = [r["name"] for sid, r in self.recs.items() if sid not in self.vanilla and r["type"] in (18, 19)
                 and r["int"].get("repetition limit", 0) not in range(7)]
        self.assertEqual([], wrong)                         # 24 is no pause at all
        self.assertEqual(3, self.roots["al_uc_alms"]["int"]["repetition limit"])

    def test_a_hint_at_an_errand_stops_once_its_taken(self):
        for hint, quest in (("exile", "name"), ("ronin", "hum"), ("sib", "sibling"), ("doubter", "page"), ("tc", "debt")):
            root = self.roots[f"ds_{hint}_errand"]
            offer = self.roots[f"de_{quest}_offer"]
            mine, theirs = ({e[0] for e in r["ref"].get("conditions", ())} for r in (root, offer))
            shared = [self.recs[s] for s in mine & theirs if s in self.recs and s not in self.vanilla]
            self.assertTrue(shared, hint)

    def test_a_town_thats_hunting_you_isnt_warm(self):
        friends = [n for n in self.roots if self.heard_on(n) == {FRIEND}]
        self.assertGreater(len(friends), 100)
        cold = [n for n in friends if not any((self.recs.get(c[0]) or {"int": {}})["int"].get("condition name") == 5
                                              for c in self.roots[n]["ref"].get("conditions", ()))
                and 19100 not in self.codes_on(self.roots[n])]
        self.assertEqual([], cold)

    def test_a_skeleton_doesnt_ask_for_bandages(self):
        for name in ("sq_win_nearly_ko", "sq_healed_start"):
            for line in (self.recs[e[0]] for e in self.roots[name]["ref"]["lines"]):
                texts = " ".join(str(v) for v in line["str"].values())
                if any(w in texts for w in ("bleed", "andage", "blood", "sew me")):
                    self.assertTrue(line["ref"].get("my race"), texts[:80])

    def test_guards_of_the_holy_nation_dont_look_away(self):
        me = next(s for s, r in self.recs.items() if r is self.roots["ds_sib_wanted"])
        speakers = {r["name"] for r in self.recs.values() if any(e[0] == me for e in r["ref"].get("dialogs", ()))}
        self.assertTrue(speakers)
        self.assertEqual([], [n for n in speakers if "guard" in n.lower() or "paladin" in n.lower()])

    def test_arrival_lines_describe_the_region_they_are_said_in(self):
        banter = json.loads((Path(__file__).parent / "content" / "squad_banter.json").read_text(encoding="utf-8"))["dialogues"]
        for region, wrong in (("Shem", ("waystation", "Grey, grey")), ("The Iron Trail", ("urple", "satellite")), ("Purple Sands", ("spider", "Glass")),
                              ("Greenbeach", ("UC", "irate")), ("Stormgap Coast", ("Crab", "crab"))):
            mine = [d for d in banter if region in d.get("zones", ()) and d["id"].startswith("sq_arrive_") and len(d["zones"]) < 3]
            self.assertEqual(1, len(mine), region)
            said = " ".join(t for ln in mine[0]["lines"] for t in ln["say"])
            self.assertEqual([], [w for w in wrong if w in said], region)

    def test_nobody_reads_the_same_sentence_twice(self):
        gossip = json.loads((Path(__file__).parent / "content" / "x_outlaw_gossip.json").read_text(encoding="utf-8"))
        for d in gossip["dialogues"]:
            for line in d["lines"]:
                self.assertEqual(len(line["say"]), len(set(line["say"])), d["id"])


class Splitting(unittest.TestCase):
    """The compiler's two splits: they add a check to the lines that need it and leave the rest of the dialogue as likely as before."""
    def setUp(self):
        self.c = compiler_for()
        self.c.leads_state = lambda who, ctx: f"{who} is alive"

    def test_only_the_wordings_that_name_the_leader_wait_on_them(self):
        d = self.c.while_leads({"while_leads": "Dust King", "lines": [{"say": ["Three hundred.", "The Dust King gets his cut."]}, {"say": ["Pay up."]}]}, "x")
        self.assertEqual([["Three hundred.", "The Dust King gets his cut."], ["Three hundred."], ["Pay up."]], [ln["say"] for ln in d["lines"]])
        self.assertEqual([[["Dust King is alive", True]], None, None], [ln.get("states") for ln in d["lines"]])
        self.assertEqual([-2, None, None], [ln.get("_bonus") for ln in d["lines"]])

    def test_a_leader_nobody_names_is_an_error(self):
        self.c.while_leads({"while_leads": "Dust King", "lines": [{"say": ["Pay up."]}]}, "x")
        self.assertTrue(self.c.errors)

    def test_only_news_that_says_tonight_goes_stale(self):
        d = {"states": [["Merin killed by player", True]], "lines": [{"say": ["Merin is dead. We drink tonight!", "Merin is dead."]}]}
        split = self.c.just_now(d)["lines"]
        self.assertEqual("Merin killed by player", split[0]["_just_now"])
        self.assertEqual(["Merin is dead."], split[1]["say"])
        self.assertNotIn("_just_now", split[1])
        quiet = {"states": [["Merin killed by player", False]], "lines": d["lines"]}
        self.assertEqual(quiet, self.c.just_now(quiet))


if __name__ == "__main__":
    unittest.main()

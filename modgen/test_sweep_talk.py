"""Who says what in the finished mod: the talk findings of modgen/SWEEP.md, checked on the built data. Needs TWR_GAME_DATA and TWR_TALK_MOD
(a finished LivingWasteland.mod); the compiler's own rules are tested without them."""
import json
import os
import re
import unittest
from pathlib import Path

from test_relation_checks import compiler_for

DATA, MOD = os.environ.get("TWR_GAME_DATA"), os.environ.get("TWR_TALK_MOD")
PACKAGE, CHARACTER, ROOT, LINE, SQUAD, STATE = 73, 1, 18, 19, 52, 110
STRANGER, ENEMY, FRIEND, CROWD, ARRIVE, TALK_TO, TOWN = 3, 66, 67, 74, 48, 1, 47
ROBBERS = {"Skin Bandits", "Dust Bandits", "Starving Bandits", "Band of Bones", "Red Sabres", "Reavers", "Sand ninjas", "Black Dragon Ninjas",
           "Black Desert Ninjas", "Swamp Ninjas", "Skeleton Bandits", "Shrieking Bandits", "Crab Raiders", "Cannibals"}
FOR_HIRE = ("Ferrant Dray", "Cuddy Pell", "Elric Vosk", "Slate Fennick", "Isolde Marr")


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

    # Bric3d's log (2026-12-30): a crier shouted "Fresh news!" about a man killed 36 days earlier. The crier's copy lacked the age check.
    def test_a_rival_with_a_grudge_pays_for_nothing(self):
        """Somebody out for the squad's blood paid it for finished work. The four who called it square or gave up still may."""
        code = self.codes["rivalSelf"]
        pays = {n: r for n, r in self.roots.items() if n.endswith((" - report", " - handin dead", " - handin alive", "_report", "_report_held"))}
        self.assertGreater(len(pays), 200)
        for name, r in pays.items():
            asked = [(self.recs[c[0]]["int"]["compare by"], c[1]) for c in r["ref"]["conditions"]
                     if self.recs.get(c[0], {"int": {}})["int"].get("condition name") == code]
            self.assertEqual([(1, 3)], asked, name)

    def lines_of(self, name):
        root = next(r for r in self.recs.values() if r["name"] == name)
        return [self.recs[e[0]] for e in root["ref"]["lines"]]

    def test_each_warning_rests_on_its_own(self):
        """Bench, 2026-12-30: the squad's lookout and get-up lines came back within six hours 14 times, Mongrel's crier after about three."""
        for name, rest in (("lk_dust", 2), ("lk_uc", 2), ("cr_mg", 3), ("sq_gu_peace_wake", 3), ("sq_gu_fight_general", 3)):
            for line in self.lines_of(name):
                self.assertEqual((1, rest), (sum(1 for t in line["str"].values() if t), line["int"]["repetition limit"]), name)

    def test_the_next_giver_asked_turns_the_squad_down_in_other_words(self):
        """The refusals are shared by every offer, so one wording rests whoever said it; the bench had three givers in a row with the same one."""
        import content
        for texts in (content.REFUSE_TEXT, content.RANK_GATE_TEXT):
            self.assertGreaterEqual(len(texts), 8)
            for text in texts:
                lines = [r for r in self.recs.values() if text in r["str"].values()]
                self.assertLessEqual(len(lines), 2, text)             # one for each rank it takes
                self.assertTrue(all(r["int"]["repetition limit"] == 2 for r in lines), text)

    def test_nobody_tells_the_armless_to_buy_a_cudgel(self):
        code, unarmed = self.codes["hasHand"], {k for k, r in self.recs.items() if r["int"].get("condition name") == self.codes["hasHand"] and r["int"].get("who") == 1}
        self.assertTrue(code and unarmed)
        for name in ("ev_unarmed_bandit", "ev_unarmed_shek", "sbn_unarmed", "fd_uhl_enemy_unarmed"):
            root = next(r for r in self.recs.values() if r["name"] == name)
            self.assertTrue(any(c[0] in unarmed and c[1] == 1 for c in root["ref"]["conditions"]), name)

    def test_only_the_Holy_Nation_pays_for_its_heretic(self):
        """Ilsa Hearthmourn's crime is heresy: nothing to the United Cities (the owner, 2026-12-30). Hask Morrow robs people round Bast."""
        outlaws = {o["name"]: o for o in json.loads((Path(__file__).parent / "content" / "outlaws.json").read_text(encoding="utf-8"))["outlaws"]}
        self.assertEqual(["The Holy Nation"], outlaws["Ilsa Hearthmourn"]["bounty_factions"])
        self.assertIn("United Cities", outlaws["Hask Morrow"]["bounty_factions"])
        people = json.loads((Path(__file__).parent / "content" / "x_atlas.json").read_text(encoding="utf-8"))["atlas"]["people"]
        for name in ("Ilsa Hearthmourn", "Brother Caddoc"):
            self.assertEqual("Wanted by The Holy Nation.", people[name]["wanted_for"])

    def test_a_rival_has_words_of_their_own_when_spoken_to(self):
        for name, state in (("rv_self_grudge", 3), ("rv_self_square", 1), ("rv_self_finished", 2)):
            r = self.roots[name]
            asked = [(self.recs[c[0]]["int"]["compare by"], c[1]) for c in r["ref"]["conditions"]
                     if self.recs.get(c[0], {"int": {}})["int"].get("condition name") == self.codes["rivalSelf"]]
            self.assertEqual([(0, state)], asked, name)
            # on the bench a rival who had just called it square asked for a toll (tm_db_toll_boss) when spoken to
            self.assertGreater(r["int"]["score bonus"], self.roots["tm_db_toll_boss"]["int"]["score bonus"] + 15, name)

    def test_one_person_is_not_called_the_ones(self):
        said = [t for n, r in self.roots.items() if n.startswith("rv_") and n.endswith("_sight") for line in r["ref"]["lines"]
                for t in self.recs[line[0]]["str"].values()]
        self.assertTrue(said)
        self.assertFalse([t for t in said if "You're the ones" in t])

    def test_a_crier_calls_only_fresh_deaths_fresh(self):
        ages = {r["code"] for r in self.codes["rumours"]}
        old = set()
        for name, root in self.roots.items():
            if name.startswith("rm_") and name.endswith("_fresh_cry"):
                plain = self.roots[name[:-len("_cry")]]
                if (self.codes_on(plain) & ages) - self.codes_on(root):
                    old.add(name)
        self.assertEqual(set(), old)

    # roadmap 2.120: towns that had nobody to cry the news (Fishing Village) or stayed silent half the time (Waystation)
    def test_every_free_town_faction_with_a_crier_has_someone_to_say_it(self):
        import builder
        import speakers
        said = speakers.heard(self.recs)
        for faction in ("Deadcat", "Flotsam Ninjas", "Mongrel", "Tech Hunters"):
            own = [r for r in self.roots.values() if r["sid"] in said and builder.EV["EV_I_SEE_PLAYER_NICE_BUILDING"] in self.events.get(r["sid"], ())
                   and self.named(r, "my faction") == {faction}]
            self.assertTrue(own, f"nobody in {faction} cries the news")
            self.assertEqual({100}, {r["float"].get("chance temporary") for r in own}, faction)

    # F12, F18: robbers rob people they don't know yet, and only robbers do
    def test_robbers_threats_reach_strangers(self):
        import builder
        chase = builder.DA["DA_ATTACK_CHASE_FOREVER"]
        copies = [n for n in self.roots if n.endswith("_stranger") and n.removesuffix("_stranger") in self.roots]
        self.assertGreater(len(copies), 60)
        for name in copies:
            root = self.roots[name]
            self.assertEqual({STRANGER}, self.heard_on(name), name)
            if chase in self.effects_on(root):
                self.assertLessEqual(self.named(root, "my faction"), ROBBERS, name)
                self.assertTrue(self.named(root, "my faction") or self.named(root, "is character"), name)
                if not name.startswith("ol_"):           # a wanted raider and his band go for the squad every time (HUNT_THE_SQUAD)
                    self.assertLessEqual(min(root["float"][k] for k in ("chance permanent", "chance temporary")), 40, name)
            self.assertFalse(self.named(root, "is character") & set(FOR_HIRE), name)

    def test_a_band_that_lets_the_squad_pass_doesnt_attack(self):
        wary = [n for n in self.roots if re.fullmatch(r"gm_\w+_wary(_stranger)?", n)]
        self.assertGreater(len(wary), 15)
        for name in wary:
            self.assertIn(self.codes["favours"]["truce"], self.effects_on(self.roots[name]), name)     # and the truce ends (Truces.cs)

    # F41: an ally says what a stranger would, but not what only the unfriendly say
    def test_allies_hear_the_news_and_the_praise(self):
        both = [n for n in self.roots if {STRANGER, FRIEND} <= self.heard_on(n)]
        self.assertGreater(len(both), 200)
        self.assertTrue(any(n.startswith("rm_") for n in both) and any(n.startswith("wn_") for n in both))
        self.assertEqual([], [n for n in both if re.search(r"_(wary|bitter|smug|toll\w*|despised?)$|_stranger$|_reprisal$", n)])

    # F22: "sees an ally" starts at 50, so a line on it that needs less than 50 is never said
    def test_no_line_for_allies_needs_a_low_standing(self):
        import builder
        below = []
        for name, root in self.roots.items():
            if FRIEND not in self.heard_on(name):
                continue
            for sid, value, *_ in root["ref"].get("conditions", ()):
                c = (self.recs.get(sid) or {"int": {}})["int"]
                if c.get("condition name") == builder.DC["DC_RELATIONS"] and c.get("compare by") == 1 and value <= 50:
                    below.append(name)
        self.assertEqual([], below)

    # F13
    def test_thanks_are_on_the_event_the_helper_raises(self):
        thanks = [n for n in self.roots if re.fullmatch(r"mem_\w+_love", n)]
        self.assertEqual(10, len(thanks))
        for name in [*thanks, "mm_scar_arm", "mm_scar_leg", "mm_scar_down", "mm_scar_often", "mm_scar_quiet"]:
            self.assertEqual({CROWD}, self.heard_on(name), name)
        others = {self.recs[s]["name"] for s, ev in self.events.items() if CROWD in ev and s in self.recs} - set(thanks)
        self.assertEqual({"mm_scar_arm", "mm_scar_leg", "mm_scar_down", "mm_scar_often", "mm_scar_quiet"}, others)

    # F17: Meitou takes arrival talk from the region's list, never from a package
    def test_arrival_talk_hangs_on_regions(self):
        self.assertEqual([], [self.recs[s]["name"] for s, ev in self.events.items() if ARRIVE in ev and s in self.recs and s not in self.vanilla])
        grief = self.roots["md_grief_arrive"]["sid"]
        regions = [r["name"] for r in self.recs.values() if any(e[0] == grief for e in r["ref"].get("arrival dialog", ()))]
        self.assertGreater(len(regions), 60)

    # F35
    def test_cannibal_hunters_dont_talk_like_cannibals(self):
        for name in ("re_assassin_can_armed", "re_kidnap_can_armed", "re_thief_can_armed", "re_intruder_can_armed", "re_giveup_can",
                     "re_looted_weapon_can", "re_woke_can"):
            speakers = self.named(self.roots[name], "my faction")
            self.assertIn("Cannibals", speakers, name)
            self.assertNotIn("Cannibal Hunters", speakers, name)

    # Sonsee (Discord, 2026-12-24): Hounds offered a bounty on somebody at the other end of the map
    def test_ulla_weepers_job_is_offered_up_north_and_paid_by_those_who_gave_it_before(self):
        north, before = {"Tech Hunters", "Cannibal Hunters"}, {"Swampers", "Hounds"}
        for job in ("ol_ulla_weeper_contract", "ol_ulla_weeper_successor_contract"):
            offer, report = (next(r for r in self.recs.values() if r["name"].endswith(f"{job} - {part}")) for part in ("offer", "report"))
            self.assertEqual(north, set(self.named(offer, "my faction")), job)
            self.assertEqual(north | before, set(self.named(report, "my faction")), job)
            carriers = {r["name"] for r in self.recs.values() if r["type"] == 73 and any(e[0] == report["sid"] for e in r["ref"].get("dialogs", ()))}
            offering = {r["name"] for r in self.recs.values() if r["type"] == 73 and any(e[0] == offer["sid"] for e in r["ref"].get("dialogs", ()))}
            self.assertTrue(carriers - offering, job)

    # F40
    def test_a_switch_silences_its_own_packs_and_no_others(self):
        import meitou_target
        here = Path(__file__).parent / "content"
        owner = {}
        for path in here.glob("*.json"):
            pack = json.loads(path.read_text(encoding="utf-8"))
            if isinstance(pack, dict):
                for d in pack.get("dialogues", ()):
                    owner[d["id"]] = pack.get("feature")
        for feature in ("alms", "titles", "memorials"):
            code = meitou_target.FEATURE_CODES[feature]
            gated = {n for n, r in self.roots.items() if code in self.codes_on(r)}
            wanted = {n for n in self.roots if owner.get(n) == feature}
            self.assertTrue(wanted, feature)
            self.assertEqual(set(), wanted - gated, feature)
            self.assertEqual(set(), {n for n in gated if n in owner and owner[n] != feature}, feature)

    # F37
    def test_town_talk_asks_for_a_town(self):
        towns = [n for n in self.roots if n.startswith("nv_enter_town_")]
        self.assertGreaterEqual(len(towns), 6)
        for name in towns:
            self.assertIn(self.codes["livedIn"], self.codes_on(self.roots[name]), name)

    # A player's log, 2026-12-22: a guard of the Shek Kingdom had "a word I can't carry home myself"
    def test_an_exiles_words_are_not_said_by_the_kingdoms_own(self):
        exiles = [n for n in self.roots if n.startswith("ds_exile_")] + ["de_name_offer"]
        self.assertGreaterEqual(len(exiles), 12)
        for name in exiles:
            asked = {(self.recs[sid]["int"].get("condition name"), value) for sid, value, *_ in self.roots[name]["ref"]["conditions"]}
            self.assertIn((self.codes["ofTheKingdom"], 0), asked, name)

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

    # F39
    def test_beggars_arent_soldiers(self):
        for name in ("al_uc_alms", "al_uc_alms_2", "hz_uc_bar_skinless", "gq_uc_edge"):
            self.assertLessEqual(self.carriers[self.roots[name]["sid"]], {"civilian normal", "Empire bar patron"}, name)

    # F33
    def test_a_leaders_own_business_comes_before_our_small_talk(self):
        ours = [r for n, r in self.roots.items() if n.startswith(("bv_grim_t_", "bv_esata_t_", "bv_phx_t_"))]
        self.assertEqual(12, len(ours))
        for r in ours:
            self.assertIn(TALK_TO, self.heard_on(r["name"]))
            self.assertLessEqual(r["int"]["score bonus"], -28, r["name"])

    # F30: five wanted raiders and their successors go for the squad when they see it, and for nobody else (the user, 2026-12-23)
    def test_the_dangerous_outlaws_pick_fights_with_the_squad_alone(self):
        import builder
        jobs = {}
        for r in self.recs.values():
            if r["type"] == SQUAD and r["sid"] not in self.vanilla:
                jobs[r["name"]] = self.named(r, "AI packages")
        chase, sees = builder.DA["DA_ATTACK_CHASE_FOREVER"], builder.EV["EV_I_SEE_NEUTRAL_SQUAD"]
        for name in ("Hask Morrow", "Ilsa Hearthmourn", "Hodd Crake", "Pyke Ludlow", "Aldric Roane",
                     "Tobin Ashe", "Brother Caddoc", "Wenna Crake", "Esme Ludlow", "Brother Hale"):
            for squad in (f"{name} squad", f"{name} reprisal"):
                self.assertNotIn("Patrol map aggressive (short range) LOOTING", jobs.get(squad, ()), squad)
            root = self.roots[f"ol_{name.lower().replace(' ', '_')}_taunt_stranger"]
            self.assertEqual({sees}, self.heard_on(root["name"]), name)
            self.assertIn(chase, self.effects_on(root), name)
            asks = {(self.recs[e[0]]["int"]["condition name"], self.recs[e[0]]["int"].get("who"), e[1]) for e in root["ref"]["conditions"]}
            self.assertIn((builder.DC["DC_IS_PLAYER"], 1, 1), asks, name)
            self.assertIn((builder.DC["DC_IN_A_NON_PLAYER_TOWN"], 0, 0), asks, name)
            self.assertNotIn(19103, self.codes_on(root), name)        # the talk amount must not decide whether they attack
            self.assertEqual({name}, {self.recs[e[0]]["name"] for e in root["ref"]["is character"]}, name)
        for name in FOR_HIRE:
            self.assertNotIn(chase, self.effects_on(self.roots.get(f"ol_{name.lower().replace(' ', '_')}_taunt_stranger", {"ref": {}})), name)

    def test_no_wanted_outlaw_sells_peace(self):
        brokers = [r["name"] for sid, r in self.recs.items() if r["type"] == CHARACTER and sid not in self.vanilla and "Pacifier" in self.named(r, "dialogue package")]
        self.assertEqual([], brokers)

    # F36, F19: nobody speaks of a leader as ruling, or of a recruit as for hire, without asking after them
    def test_deserters_dont_preach_like_paladins(self):
        """Hask Morrow, a Sentinel who stopped believing, told a woman with a sword she was a heresy (the test bench)"""
        him = [r for r in self.recs.values() if r["type"] == CHARACTER and r["sid"] not in self.vanilla
               and r["name"] in ("Hask Morrow", "Tobin Ashe", "Aldric Roane", "Brother Hale")]
        self.assertEqual(4, len({r["name"] for r in him}))
        for r in him:
            self.assertFalse([p for p in self.named(r, "dialogue package") if "Paladin" in p or "Holy Nation" in p])
            self.assertTrue(self.named(r, "dialogue package"))

    def test_a_leader_named_in_passing_still_leads(self):
        for name, leader in (("tm_db_toll_boss", "Dust King"), ("cr_uc", "Emperor|Tengu"), ("cr_hn", "Phoenix"), ("lk_hounds", "Grim"),
                             ("bb_al_k_far_shek", "Stone Golem"), ("sb_hunt_bar", "Savant"), ("fv_twinblades_bar", "Big Fang"),
                             # the wider pass: talk about one leader that takes another for granted
                             ("ba_phoenix_dead_uc_bar", "Emperor|Valtena"), ("ba_seta_dead_hn_vow", "Phoenix|Valtena"), ("ba_bug_imp_face", "Stone Golem"),
                             ("ba_esata_alive_shek", "Bayan"), ("ba_seto_dead_shek", "Stone Golem|Esata"), ("ba_bayan_dead_shek", "Stone Golem|Esata"),
                             ("ba_tinfist_imp_slavers", "Emperor"), ("bc_longen_alive_tg_bar", "Tengu"), ("bc_longen_alive_slaves_bar", "Tinfist"),
                             ("bc_grey_on_slaver_boss_dead", "Tinfist"), ("bd_hex_imprisoned_any", "Emperor"), ("bb_fb_alive_shek", "Stone Golem"),
                             ("ds_exile_bar_kingdom", "Stone Golem"), ("ds_prag_bar_zealots", "Stone Golem|Bayan"), ("hz_shek_face_north", "Stone Golem"),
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
        """Meitou remembers who died or was jailed for unique characters only. There are many Fog Princes."""
        dead_ends = [(r["name"], self.recs[s[0]]["name"]) for sid, r in self.recs.items() if sid not in self.vanilla
                     for s in r["ref"].get("world state", ()) if s[0] in self.recs
                     for npc in self.recs[s[0]]["ref"].get("NPC is", ()) if npc[0] in self.recs and not self.recs[npc[0]]["bool"].get("unique")]
        self.assertEqual([], dead_ends)
        held = {h["code"] for h in self.codes["namedHeld"]}
        for name in ("iq_fog_report_held", "bc_fogprince_imprisoned_bar", "fn_fog_prince_taken"):
            self.assertTrue(held & self.codes_on(self.roots[name]), name)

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
        for name in ("al_uc_alms", "mem_as_love"):
            self.assertEqual(3, self.roots[name]["int"]["repetition limit"], name)

    def test_a_hint_at_an_errand_stops_once_its_taken(self):
        for hint, quest in (("exile", "name"), ("ronin", "hum"), ("sib", "sibling"), ("doubter", "page"), ("tc", "debt")):
            root = self.roots[f"ds_{hint}_errand"]
            offer = self.roots[f"de_{quest}_offer"]
            mine, theirs = ({e[0] for e in r["ref"].get("conditions", ())} for r in (root, offer))
            shared = [self.recs[s] for s in mine & theirs if s in self.recs and s not in self.vanilla]
            self.assertTrue(shared, hint)

    def test_bread_offered_is_bread_given(self):
        for name in ("ev_starve_aid", "ds_retainer_hungry", "ds_rem_hungry", "ds_sib_hungry", "ds_tc_hungry", "ds_rk_hungry"):
            for line in self.roots[name]["ref"]["lines"]:
                self.assertEqual({"Bread"}, self.named(self.recs[line[0]], "give item"), name)

    def test_a_town_thats_hunting_you_isnt_warm(self):
        friends = [n for n in self.roots if self.heard_on(n) == {FRIEND}]
        self.assertGreater(len(friends), 100)
        cold = [n for n in friends if not any((self.recs.get(c[0]) or {"int": {}})["int"].get("condition name") == 5
                                              for c in self.roots[n]["ref"].get("conditions", ()))
                and 19100 not in self.codes_on(self.roots[n])]
        self.assertEqual([], cold)

    def test_a_raid_the_squad_broke_isnt_the_paladins_work(self):
        raids = json.loads((Path(__file__).parent / "content" / "x_raids.json").read_text(encoding="utf-8"))
        ids = {d["id"] for d in raids["dialogues"]}
        self.assertTrue({f"on_raid_{r['name']}_beaten_bar" for r in raids["raids"]} <= ids)
        for swap in raids["word_swaps"]:
            self.assertEqual([], [ln["say"] for ln in swap["lines"] if ln["say"][-1].isdigit()], swap["name"])     # "Cannibal Village 2"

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

    # a squad copied from a vanilla one kept its "only once the Phoenix is dead", and five outlaws never appeared
    def test_none_of_our_squads_waits_for_a_world_state(self):
        ours = [r for r in self.recs.values() if r["type"] == 52 and r["sid"].endswith("LivingWasteland.mod")]
        self.assertGreater(len(ours), 100)
        self.assertEqual([], [r["name"] for r in ours if r["ref"].get("world state")])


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

    def test_the_squad_doesnt_wonder_about_its_own_prisoner(self):
        """"Somebody is caged over there. Do we know why?", said every six hours about the Queen in the squad's own cage (the test bench)"""
        with open("content/captives.json", encoding="utf-8") as f:
            talk = {d["id"]: d for d in json.load(f)["dialogues"]}
        for name in ("honorable", "traitorous", "fearful"):
            self.assertIn({"cond": "DC_IMPRISONED_BY_TARGET", "who": "target", "value": 0}, talk["pc_sq_see_caged_" + name]["if"])

    def test_nobody_says_where_the_squad_has_been_without_asking(self):
        """A mercenary in The Hub told a squad an hour old "You've been in the red grass" (the test bench, 2026-12-23)."""
        claims = re.compile(r"You have been north|You've been in the red grass|Fresh from the Plains|You smell of the (Pits|unclean)|has been in the Roam|"
                            r"Another one back from the dark|come back from the north. You have it|Whatever you saw is in them|has walked into the wrong thing")
        asked = 0
        def look(node):
            nonlocal asked
            if isinstance(node, dict):
                if "lines" in node and claims.search(json.dumps(node["lines"], ensure_ascii=False)):
                    self.assertTrue(any("been_in" in c for c in node.get("lw_if", ())), node["id"])
                    asked += 1
                for v in node.values():
                    look(v)
            elif isinstance(node, list):
                for v in node:
                    look(v)
        look(json.loads((Path(__file__).parent / "content/horror_regions.json").read_text(encoding="utf-8")))
        self.assertGreaterEqual(asked, 7)

    def test_only_news_that_says_tonight_goes_stale(self):
        d = {"states": [["Merin killed by player", True]], "lines": [{"say": ["Merin is dead. We drink tonight!", "Merin is dead."]}]}
        split = self.c.just_now(d)["lines"]
        self.assertEqual("Merin killed by player", split[0]["_just_now"])
        self.assertEqual(["Merin is dead."], split[1]["say"])
        self.assertNotIn("_just_now", split[1])
        quiet = {"states": [["Merin killed by player", False]], "lines": d["lines"]}
        self.assertEqual(quiet, self.c.just_now(quiet))


class HolyGreetings(unittest.TestCase):
    """The Holy Nation holds Skeletons to be the Deceiver's and attacks them on its land. A Sentinel told one that the Lord of Light welcomes all
    who come in peace (the test bench, 2026-12-23)."""
    WARM = {"everyday_hub": "ev_mem_hn_new", "x_undercurrents": "uc_phoenix_hn_neut", "dissent": "ds_sib_stranger", "x_native": "nv_jaded_the_holy_nation"}

    def test_no_blessing_for_a_skeleton(self):
        for pack, line in self.WARM.items():
            text = (Path(__file__).parent / "content" / f"{pack}.json").read_text("utf-8")
            races = next(d for d in json.loads(text)["dialogues"] if d["id"] == line).get("target_races", [])
            self.assertIn("Greenlander", races, line)
            self.assertFalse([r for r in races if "Skeleton" in r or "P4" in r], line)


class FullSquad(unittest.TestCase):
    def test_every_recruit_says_theres_no_room(self):
        """DC_IS_RECRUITABLE is no with a full squad, so the hire talk couldn't open and they had nothing to say (test bench, 2026-12-23)."""
        text = (Path(__file__).parent / "content" / "recruits.json").read_text("utf-8")
        talk = {d["id"]: d for d in json.loads(text)["dialogues"]}
        for name in [i.removesuffix("_recruit") for i in talk if i.endswith("_recruit")]:
            full = talk.get(f"{name}_full", {})
            self.assertEqual(talk[f"{name}_recruit"]["characters"], full.get("characters"), name)
            self.assertEqual([{"cond": "DC_IS_RECRUITABLE", "who": "me", "value": 0}], full["if"], name)
            self.assertLess(full["score"], talk[f"{name}_recruit"]["score"], name)


class WhoeverYouCarry(unittest.TestCase):
    """The bench, 2026-12-23: everyone on a squad's shoulder was "he", women too. A line about whoever is carried names no sex."""
    # these talk of someone else: Okran, the speaker, a man in the next cage, a sword's owner
    OTHERS = {"pc_hn_talk", "pc_hn_hostile", "pc_uc_captive", "pc_canh_freed", "ds_tc_captive"}

    def test_a_line_about_a_captive_fits_a_woman(self):
        import re
        wrong = []

        def look(where, lines):
            for line in lines:
                wrong.extend(f"{where}: {say}" for say in line.get("say") or [] if re.search(r"\b(he|him|his)\b", say, re.I))
                look(where, line.get("then") or [])
        for file in sorted((Path(__file__).parent / "content").glob("*.json")):
            data = json.loads(file.read_text(encoding="utf-8"))
            for d in data.get("dialogues", []) if isinstance(data, dict) else []:
                if re.match(r"pc_|ev_bounty_|ev_enslave_|sq_arrive_captive|sq_see_neutral_|sb_sq_carry|sb_v_\w+_carrier|al_arrive_\w+_carry|ds_tc_captive", d["id"]) \
                        and d["id"] not in self.OTHERS:
                    look(d["id"], d["lines"])
        self.assertEqual([], wrong)


class WrittenOnce(unittest.TestCase):
    def test_a_greeting_with_one_version_waits_two_days(self):
        """A Tech Hunter town said the same line about the Ashlands to the squad three times in twenty hours (test bench, 2026-12-23)."""
        def dialogues(node):
            if isinstance(node, dict):
                if "id" in node and "lines" in node:
                    yield node
                node = list(node.values())
            if isinstance(node, list):
                for child in node:
                    yield from dialogues(child)
        often = [d["id"] for path in (Path(__file__).parent / "content").glob("[a-z]*.json") for d in dialogues(json.loads(path.read_text("utf-8")))
                 if d.get("event") == "EV_I_SEE_NEUTRAL_SQUAD" and d.get("player_only") and d.get("repeat") in (0, 1, 2, 6) and
                 sum(len(line["say"]) for line in d["lines"] if isinstance(line.get("say"), list)) == 1]
        self.assertEqual([], often)

    def test_the_squads_own_animal_is_not_wildlife(self):
        """"Wildlife. Check direction. Avoid.", of the squad's own animal, five times in three days (Meitou #3643)."""
        packs = json.loads((Path(__file__).parent / "content" / "squad_banter.json").read_text("utf-8"))

        def find(node):
            if isinstance(node, dict):
                if node.get("id") == "sq_see_animals":
                    return node
                node = list(node.values())
            return next((hit for child in node if (hit := find(child))), None) if isinstance(node, list) else None
        self.assertIn({"cond": "DC_SQUAD_ONLY_ANIMALS", "who": "target", "value": 1}, find(packs)["if"])


if __name__ == "__main__":
    unittest.main()

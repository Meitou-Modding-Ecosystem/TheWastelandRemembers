"""Pengo1 (Discord, 2026-12-29): a squad member enslaved at Rebirth talked as if just passing, and guards spoke of a runaway like a
bystander: "I will not call the guard. I am only a pilgrim." The game gives the Holy Nation's and the United Cities' lines to their soldiers."""
import json
import sys
import unittest
from pathlib import Path

HERE = Path(__file__).parent
sys.path.insert(0, str(HERE))
from content import Compiler  # noqa: E402

LAW = {"The Holy Nation", "United Cities", "Police"}


def dialogues():
    for path in sorted((HERE / "content").glob("*.json")):
        pack = json.loads(path.read_text(encoding="utf-8"))
        for d in pack.get("dialogues", []) if isinstance(pack, dict) else []:
            yield d


def asks(d, cond, who):
    return next((c.get("value") for c in d.get("if") or [] if c["cond"] == cond and c.get("who") == who), None)


class CaptiveTalkTest(unittest.TestCase):
    def test_talk_of_the_road_is_for_the_free(self):
        found = {d["id"]: d for d in dialogues()}
        for name in ("sq_arrive_rebirth", "sq_see_neutral_general", "sq_dust_storm", "nv_enter_town_brave", "lk_army", "pc_sq_see_caged_fearful",
                     "sq_gu_fight_starving", "sq_gu_unnec", "sq_gu_peace_wake"):
            self.assertTrue(Compiler.squad_at_large(found[name]), name)
        for name in ("pc_shek_waking", "pc_hn_passing", "sq_caged", "sq_poison_gas", "ev_escaped_hn", "nv_slave_alone"):
            self.assertFalse(Compiler.squad_at_large(found[name]), name)

    def test_the_law_leaves_a_runaway_in_shackles_to_the_chase(self):
        """The guards have their own shouts for one (re_escaping_slave_*, pc_escaped_*): no idle remark on top."""
        seen = 0
        for d in dialogues():
            if d["event"] != "EV_I_SEE_NEUTRAL_SQUAD" or not LAW & set(d.get("factions") or []) or d.get("packages"):
                continue
            if asks(d, "DC_IS_ESCAPED_SLAVE", "target") == 1:
                seen += 1
                self.assertEqual(0, asks(d, "DC_IS_SLAVE", "target"), d["id"])
            if asks(d, "DC_IS_SLAVE", "target") == 1:
                seen += 1
                self.assertEqual(0, asks(d, "DC_IS_ESCAPED_SLAVE", "target"), d["id"])
        self.assertGreaterEqual(seen, 4)

    def test_nobody_greets_a_slave_like_a_traveller(self):
        found = {d["id"]: d for d in dialogues()}
        for name in ("ev_mem_hn_new", "gb_hn_f_alone_pal", "gb_hn_f_armed_pal", "uc_hub_neut"):
            self.assertTrue(Compiler.for_free_folk(found[name]), name)
        for name in ("ev_slave_hn", "ev_slave_free", "ev_escaped_free", "pc_hn_passing", "sq_see_neutral_general"):
            self.assertFalse(Compiler.for_free_folk(found[name]), name)

    def test_a_slave_is_not_asked_for_alms_or_money_owed(self):
        found = {d["id"]: d for d in dialogues()}
        for name in ("al_hn_offering", "ht_hn_pardon", "rc_venna_recruit", "vv_hobbs_talk", "bv_longen_t", "bv_tengu_t_resp"):
            self.assertTrue(Compiler.talk_with_the_free(found[name]), name)
        self.assertNotIn("/HOLYGREET/, brother", str(found["pc_bail_inquisitor"]))      # the greeting ends in it: "Divine blessings, brother, brother."
        self.assertTrue(Compiler.on_the_traveller(found["ev_mem_hn_soon"]))             # "Back so quickly." to a man in a cage
        for word in ("uc_narko_hn_neut", "hz_hn_face", "gb_hn_m_women_pal", "ht_hn_t1_c", "fv_police_sight", "nt_hn_f_alone",
                     "hw_watch_m_stepaside", "bv_esata_n_wary"):              # "Keep out of the old roots after dusk." to a man in a cage
            self.assertTrue(Compiler.on_the_traveller(found[word]), word)
        self.assertFalse(Compiler.on_the_traveller(found["ba_seta_alive_hn"]))          # gossip carries into a cell
        for name in ("pc_buy_hn", "pc_bail_inquisitor"):        # a Rebirth guard asked his own slave "Do you come to confess, to report, or to pay?"
            self.assertTrue(Compiler.talk_with_the_free(found[name]), name)
        for name in ("fd_rs_talk_place", "pc_hn_talk"):         # the enslaved among themselves, and what speaks of captivity
            self.assertFalse(Compiler.talk_with_the_free(found[name]), name)
        for name in ("ev_bounty_small_hn", "ev_bounty_slaver"):
            self.assertTrue(Compiler.for_free_folk(found[name]), name)

    def test_a_remark_at_the_squad_comes_from_somebody_else(self):
        """Meitou #4406 (2026-12-30): the squad's leader told his own men "You're with the Headtakers, aren't you"."""
        found = {d["id"]: d for d in dialogues()}
        compiler = Compiler.__new__(Compiler)
        compiler.target = "meitou"
        for name in ("nt_town_headtakers", "wn_the_holy_nation_march", "nt_bar_headtakers", "ds_exile_ally", "hz_far_drifter"):
            self.assertTrue(compiler.from_outside(found[name]), name)
        for name in ("sq_see_neutral_general", "sq_win_brave", "wn_the_holy_nation_march_bar", "al_hn_offering"):
            self.assertFalse(compiler.from_outside(found[name]), name)

    def test_soldiers_do_not_talk_like_bystanders(self):
        for d in dialogues():
            if not LAW & set(d.get("factions") or []) or d.get("packages") or d.get("characters") or d["event"] == "EV_BAR_TALK":
                continue
            for line in d["lines"]:
                for text in line.get("say", []):
                    self.assertNotRegex(text, r"(?i)only a pilgrim|not call the guard|scream for the paladins|eye contact with the guards|send for the paladins", d["id"])


if __name__ == "__main__":
    unittest.main()

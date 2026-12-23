"""Tests for listener_check.py (IMMERSION_AUDIT.md): lines that don't fit who hears them."""
import json
import os
import tempfile
import unittest

import listener_check as lc

FEMALE = {"cond": "DC_IS_FEMALE", "who": "target", "value": 1}
MALE = {"cond": "DC_IS_FEMALE", "who": "target", "value": 0}


def rows(*dialogues):
    return lc.check_pack("t.json", {"dialogues": list(dialogues)})


def dlg(say, **kw):
    return dict({"id": "d", "event": "EV_I_SEE_NEUTRAL_SQUAD", "lines": [{"say": say}]}, **kw)


class JobTexts(unittest.TestCase):
    def test_what_job_givers_say_is_read_too(self):
        # SWEEP.md: "End him, flatskin." and "brother" sat in quests and contracts, which nothing read
        pack = {"quests": [{"id": "q", "offer": {"say": ["Find him, flatskin."], "accept": ["Yes."]}, "steps": [{"say": ["Sit, brother."]}],
                            "report": {"say": ["Take the cats, flatskin."]}}],
                "contracts": [{"id": "c", "offer": ["End him, flatskin."], "report": ["Good."]}]}
        self.assertEqual(["A-flatskin", "A-flatskin", "A-flatskin", "A-gender"], sorted(r["rule"] for r in lc.check_pack("t.json", pack)))


class Flatskin(unittest.TestCase):
    def test_said_to_anyone_is_flagged(self):
        # roadmap 2.123: Shek squads were called flatskin (bd_rane_neutral)
        r = rows(dlg("Look up, flatskin. That's my height."))
        self.assertEqual([x["rule"] for x in r], ["A-flatskin"])

    def test_the_vanilla_swap_is_fine(self):
        self.assertEqual(rows(dlg("Look up, /FLATSKIN/. That's my height.")), [])

    def test_fine_when_only_humans_can_hear(self):
        self.assertEqual(rows(dlg("Look up, flatskin.", target_races=["Greenlander", "Scorchlander"])), [])

    def test_flagged_when_a_shek_can_hear(self):
        self.assertTrue(rows(dlg("Look up, flatskin.", target_races=["Greenlander", "Shek"])))

    def test_humans_in_general_are_fine(self):
        for text in ("The flatskin lands have many such.", "A flatskin lord, but a kill is a kill.",
                     "Flatskins never learn."):
            self.assertEqual(rows(dlg(text)), [], text)

    def test_a_line_under_a_line_is_checked(self):
        d = dlg("Hm.")
        d["lines"][0]["then"] = [{"say": "Draw, flatskin."}]
        self.assertTrue(rows(d))


class Address(unittest.TestCase):
    def test_brother_to_anyone_is_flagged(self):
        r = rows(dlg("Walk in the light, brother."))
        self.assertEqual([x["rule"] for x in r], ["A-gender"])

    def test_brother_is_fine_when_only_men_hear(self):
        d = dlg("Walk in the light, brother.")
        d["lines"][0]["if"] = [MALE]
        self.assertEqual(rows(d), [])

    def test_the_woman_line_is_fine_for_women(self):
        d = dlg("Walk in the light, woman.")
        d["lines"][0]["if"] = [FEMALE]
        self.assertEqual(rows(d), [])

    def test_a_hiver_takes_male_address(self):
        # kenshi.wiki/hive: other races call Hivers "he"; vanilla's /BROTHER/ gives "brother" to anyone not female
        self.assertEqual(rows(dlg("Speak, sir.", target_races=["Hive Prince"], **{"if": []})), [])

    def test_female_address_to_a_hiver_is_flagged(self):
        self.assertTrue(rows(dlg("Speak, madam.", target_races=["Hive Prince"])))

    def test_the_swap_is_fine(self):
        self.assertEqual(rows(dlg("Walk in the light, /BROTHER/.")), [])

    def test_his_own_brother_is_fine(self):
        self.assertEqual(rows(dlg("Blood Bandits ate my brother.")), [])

    def test_a_wanted_man_is_flagged(self):
        self.assertTrue(rows(dlg("A wanted man. Splendid.")))

    def test_the_player_speaking_is_heard_by_the_speaker(self):
        d = {"id": "d", "event": "EV_PLAYER_TALK_TO_ME", "races": ["Greenlander"],
             "if": [{"cond": "DC_IS_FEMALE", "who": "me", "value": 0}],
             "lines": [{"say": "Hello.", "then": [{"say": "Evening, sir.", "speaker": "T_TARGET_IF_PLAYER"}]}]}
        self.assertEqual(rows(d), [])
        d["if"] = []
        self.assertTrue(rows(d))


class Skeletons(unittest.TestCase):
    def test_skin_threat_to_anyone_is_flagged(self):
        self.assertEqual([x["rule"] for x in rows(dlg("Your skin looks fresh."))], ["B-skeleton"])

    def test_skin_threat_for_humans_only_is_fine(self):
        self.assertEqual(rows(dlg("Your skin looks fresh.", target_races=["Greenlander", "Scorchlander"])), [])

    def test_a_starving_listener_is_never_a_skeleton(self):
        # kenshi.wiki/skeleton: skeletons don't experience hunger, so DC_STARVING on the target rules them out
        self.assertEqual(rows(dlg("You're starving. Eat.", **{"if": [{"cond": "DC_STARVING", "who": "target", "value": 1}]})), [])
        self.assertTrue(rows(dlg("You're starving. Eat.")))


class SquadSize(unittest.TestCase):
    def test_all_of_you_is_flagged(self):
        self.assertEqual([x["rule"] for x in rows(dlg("Kneel, all of you!"))], ["F-size"])

    def test_fine_when_the_size_is_a_condition(self):
        self.assertEqual(rows(dlg("Kneel, all of you!", **{"if": [{"cond": "DC_SQUAD_SIZE", "who": "target",
                                                                     "cmp": ">", "value": 2}]})), [])


class Allowlist(unittest.TestCase):
    def run_with(self, pack, allow):
        with tempfile.TemporaryDirectory() as d:
            os.mkdir(os.path.join(d, "content"))
            with open(os.path.join(d, "content", "p.json"), "w", encoding="utf-8") as fh:
                json.dump(pack, fh)
            ap = os.path.join(d, "allow.json")
            with open(ap, "w", encoding="utf-8") as fh:
                json.dump(allow, fh)
            return lc.run(os.path.join(d, "content"), ap)

    def test_a_reviewed_row_passes_and_a_changed_line_is_checked_again(self):
        pack = {"dialogues": [dlg("Kneel, all of you!")]}
        entry = {"rule": "F-size", "id": "d", "text": "Kneel, all of you!", "why": "test"}
        found, stale = self.run_with(pack, [entry])
        self.assertTrue(all(r["reviewed"] for r in found))
        self.assertEqual(stale, [])
        pack["dialogues"][0]["lines"][0]["say"] = "Kneel, all of you, now!"
        found, stale = self.run_with(pack, [entry])
        self.assertFalse(found[0]["reviewed"])
        self.assertEqual(len(stale), 1)


class Content(unittest.TestCase):
    def test_every_line_in_the_mod_fits_its_listener_or_is_reviewed(self):
        found, stale = lc.run()
        open_rows = [f"{r['file']} {r['id']}: {r['text'][:60]}" for r in found if not r["reviewed"]]
        self.assertEqual(open_rows, [], "run python3 listener_check.py and fix or review these")
        self.assertEqual(stale, [])


if __name__ == "__main__":
    unittest.main()

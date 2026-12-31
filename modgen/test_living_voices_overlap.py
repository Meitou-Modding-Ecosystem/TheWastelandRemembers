"""Living Voices voices after-battle talk and first aid itself (its CoveredTopics: AfterBattle, PatchingUp). TWR's squad lines for those
moments carry {"voices_cover": topic, "value": 0} and stand down while it runs (COMPATIBILITY.md, Living Voices row). A lone survivor's
lines (sq_win_alone: nobody of the squad within 50 m to talk to) and everything Living Voices doesn't cover (lost limbs, empty kits,
weather) keep playing."""
import json
import unittest
from pathlib import Path

import meitou_target

HERE = Path(__file__).parent
HEALING = {"EV_HEALING_OTHER_START", "EV_HEALING_OTHER_FINISHED", "EV_BEING_HEALED_START", "EV_BEING_HEALED_FINISHED"}


def topics(d):
    return [c["voices_cover"] for c in d.get("lw_if") or [] if "voices_cover" in c and c.get("value") == 0]


class SquadLinesYieldToLivingVoices(unittest.TestCase):
    def test_after_battle_and_first_aid_lines_stand_down_and_the_lone_survivor_keeps_his(self):
        pack = json.loads((HERE / "content" / "squad_banter.json").read_text(encoding="utf-8"))
        for d in pack["dialogues"]:
            want = ([] if d["id"] == "sq_win_alone" else ["AfterBattle"]) if d["event"] == "EV_I_DEFEATED_SQUAD" else \
                ["PatchingUp"] if d["event"] in HEALING else []
            self.assertEqual(want, topics(d), d["id"])

    def test_every_topic_used_has_a_code(self):
        for name in Path(HERE / "content").glob("*.json"):
            pack = json.loads(name.read_text(encoding="utf-8"))
            if not isinstance(pack, dict):
                continue
            for d in pack.get("dialogues", []):
                for t in topics(d):
                    self.assertIn(t, meitou_target.VOICES_CODES, f"{name.name}: {d['id']}")


if __name__ == "__main__":
    unittest.main()

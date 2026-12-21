"""On Meitou a standing check (DC_RELATIONS) aimed at the speaker ("who": "me") compares the speaker's faction with itself and always reads
100 (Meitou DialogueSystem.Conditions.cs, RelationCondition case 1): a "<" check never passes and a ">" check always does. Lines meant to
react to the squad's standing must aim at the target. Audited packs (Common Sense 1.41) carry no speaker-side standing check; the list grows
as packs are reviewed."""
import json
import types
import unittest
from pathlib import Path

HERE = Path(__file__).parent
AUDITED = ["x_boss_voices.json", "skin_bandits.json", "faction_depth.json", "x_talk_menus.json", "dissent.json", "x_guild.json"]


def speaker_side(pack):
    for d in pack.get("dialogues", []):
        conds = list(d.get("if") or [])
        rel = d.get("relation")
        if rel and (len(rel) < 3 or rel[2] != "target"):
            yield d["id"]
        stack = list(d.get("lines") or [])
        while stack:
            line = stack.pop()
            conds += line.get("if") or []
            stack += line.get("then") or []
        if any(c.get("cond") == "DC_RELATIONS" and c.get("who", "me") == "me" for c in conds):
            yield d["id"]


class StandingChecksReadTheSquad(unittest.TestCase):
    def test_audited_packs_have_no_speaker_side_standing_check(self):
        for name in AUDITED:
            pack = json.loads((HERE / "content" / name).read_text(encoding="utf-8"))
            self.assertEqual([], sorted(set(speaker_side(pack))), name)

    def test_the_shorthand_can_read_the_target(self):
        import builder
        import content
        for rel, who in ((["<", -60], "me"), (["<", -60, "target"], "target")):
            compiler = content.Compiler(builder.ModBuilder("fixture"), types.SimpleNamespace(recs={}, find=lambda *_: []))
            compiler.target = "meitou"
            compiler.packages_for = lambda *_: ["npc-pack"]
            seen = []
            compiler.condition = lambda c, ctx: seen.append(c)
            compiler.build_dialogue({"id": "sb_fixture", "event": "EV_I_SEE_ENEMY_PLAYER", "relation": rel,
                                     "lines": [{"say": ["Our coats are always so long."]}]})
            self.assertEqual([who], [c["who"] for c in seen if c["cond"] == "DC_RELATIONS"], rel)

    def test_a_leaders_tiers_cover_hostile_to_honoured(self):
        pack = json.loads((HERE / "content" / "x_boss_voices.json").read_text(encoding="utf-8"))
        tiers = {d["id"] for d in pack["dialogues"] if d["id"].startswith("bv_esata_n_") or d["id"].startswith("bv_esata_e_")}
        self.assertTrue({"bv_esata_e_host", "bv_esata_n_wary", "bv_esata_n_hon"} <= tiers)


if __name__ == "__main__":
    unittest.main()

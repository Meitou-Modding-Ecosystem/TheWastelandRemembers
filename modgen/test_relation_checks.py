"""On Meitou a standing check (DC_RELATIONS) aimed at the speaker ("who": "me") compares the speaker's faction with itself and always reads
100 (Meitou DialogueSystem.Conditions.cs, RelationCondition case 1): a "<" check never passes and a ">" check always does. Every pack was
reviewed for it (Common Sense 1.41, finished 2026-12-22), so none may carry one, quests included, and the compiler refuses it."""
import json
import types
import unittest
from pathlib import Path

HERE = Path(__file__).parent
PACKS = sorted((HERE / "content").glob("*.json"))
OWN_FACTION = ("DC_RELATIONS", "DC_IS_ALLY", "DC_IS_ENEMY")


def speaker_side(node, where=""):
    """Where a check asks how the speaker stands with their own faction, at any depth (dialogues, lines, quest offers and steps)."""
    if isinstance(node, dict):
        where = node.get("id") or where
        if node.get("cond") in OWN_FACTION and node.get("who", "me") == "me":
            yield where
        for v in node.values():
            yield from speaker_side(v, where)
    elif isinstance(node, list):
        for v in node:
            yield from speaker_side(v, where)


def compiler_for(target="meitou"):
    import builder
    import content
    c = content.Compiler(builder.ModBuilder("fixture"), types.SimpleNamespace(recs={}, find=lambda *_: []))
    c.target = target
    return c


class StandingChecksReadTheSquad(unittest.TestCase):
    def test_no_pack_asks_how_the_speaker_stands_with_themselves(self):
        self.assertGreater(len(PACKS), 50)
        bad = {p.name: sorted(set(speaker_side(json.loads(p.read_text(encoding="utf-8"))))) for p in PACKS}
        self.assertEqual({}, {k: v for k, v in bad.items() if v})

    def test_a_quest_offer_is_searched_too(self):
        self.assertEqual(["q"], list(speaker_side({"quests": [{"id": "q", "offer": {"if": [{"cond": "DC_RELATIONS", "cmp": ">", "value": 5}]}}]})))

    def test_the_compiler_refuses_it(self):
        for cond in OWN_FACTION:
            c = compiler_for()
            self.assertIsNone(c.condition({"cond": cond, "cmp": ">", "value": 5}, "fixture"))
            self.assertIn("the target", c.errors[-1])
            self.assertIsNotNone(c.condition({"cond": cond, "who": "target", "cmp": ">", "value": 5}, "fixture"))

    def test_the_shorthand_reads_the_target(self):
        for rel in (["<", -60], ["<", -60, "target"]):
            compiler = compiler_for()
            compiler.packages_for = lambda *_: ["npc-pack"]
            seen = []
            compiler.condition = lambda c, ctx: seen.append(c)
            compiler.build_dialogue({"id": "sb_fixture", "event": "EV_I_SEE_ENEMY_PLAYER", "relation": rel,
                                     "lines": [{"say": ["Our coats are always so long."]}]})
            self.assertEqual(["target"], [c["who"] for c in seen if c["cond"] == "DC_RELATIONS"], rel)

    def test_a_first_meeting_is_offered_the_errands(self):
        """Every faction starts at 0 with the squad: an errand holds back only from someone the speaker's people dislike."""
        n = 0
        for name in ("x_courier.json", "dissent_errands.json"):
            for q in json.loads((HERE / "content" / name).read_text(encoding="utf-8"))["quests"]:
                for c in (q.get("offer") or {}).get("if") or []:
                    if c.get("cond") == "DC_RELATIONS":
                        n += 1
                        self.assertEqual((">", True), (c["cmp"], c["value"] < 0), q["id"])
        self.assertEqual(11, n)

    def test_a_leaders_tiers_cover_hostile_to_honoured(self):
        pack = json.loads((HERE / "content" / "x_boss_voices.json").read_text(encoding="utf-8"))
        tiers = {d["id"] for d in pack["dialogues"] if d["id"].startswith("bv_esata_n_") or d["id"].startswith("bv_esata_e_")}
        self.assertTrue({"bv_esata_e_host", "bv_esata_n_wary", "bv_esata_n_hon"} <= tiers)


if __name__ == "__main__":
    unittest.main()

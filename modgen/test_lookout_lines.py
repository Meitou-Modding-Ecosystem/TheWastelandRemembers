import json
import sys
import unittest
from pathlib import Path

HERE = Path(__file__).parent
sys.path.insert(0, str(HERE))
from content import Compiler  # noqa: E402

# Meitou #2949/#2939 (a player's logs): the United Cities lookout call had two lines and was said 162 times in six game days. Every
# lookout root has at least six ways to say it (the close-in calls, said seldom, at least four).
LEAST, LEAST_CLOSE = 6, 4


class LookoutLinesTest(unittest.TestCase):
    def test_each_lookout_call_has_enough_variety(self):
        pack = json.loads((HERE / "content" / "lookout.json").read_text(encoding="utf-8"))
        short = []
        for dialogue in pack["dialogues"]:
            said = {s for line in dialogue["lines"] for s in line["say"]}
            least = LEAST_CLOSE if dialogue["id"].endswith("_close") else LEAST
            if len(said) < least:
                short.append(f"{dialogue['id']}: {len(said)}")
        self.assertEqual([], short)

    def test_somebody_alone_gives_no_orders_and_does_not_say_we(self):
        """Seen on the bench (2026-12-27): a lone Wanderer called "Dust Bandits coming. Hold together." to nobody, day after day."""
        pack = json.loads((HERE / "content" / "lookout.json").read_text(encoding="utf-8"))
        for d in pack["dialogues"]:
            built = Compiler.alone_or_not(d, pack["alone_leaves_out"])["lines"]
            size = lambda line: [(c["cmp"], c["value"]) for c in line["if"] if c["cond"] == "DC_SQUAD_SIZE"]
            alone = [line for line in built if size(line) == [("==", 1)]]
            with self.subTest(d["id"]):
                self.assertEqual(len(built), len(alone) + sum(size(line) == [(">", 1)] for line in built), "nobody hears both kinds")
                said = [t for line in alone for t in line["say"]]
                self.assertGreaterEqual(len(said), LEAST_CLOSE)
                self.assertTrue(all(len(line["say"]) <= 8 and "then" not in line for line in alone))
                for t in said:
                    self.assertNotRegex(t.lower(), r"\b(we|us|our|together|nobody|flanks)\b")


if __name__ == "__main__":
    unittest.main()

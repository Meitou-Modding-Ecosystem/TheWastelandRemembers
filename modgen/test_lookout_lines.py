import json
import unittest
from pathlib import Path

HERE = Path(__file__).parent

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


if __name__ == "__main__":
    unittest.main()

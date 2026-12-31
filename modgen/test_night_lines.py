import json
import re
import unittest
from pathlib import Path

HERE = Path(__file__).parent

# Lines that say it is night right now. Each must sit in a dialogue gated to night by the game clock ("lw_if": [{"night": 1}]);
# "tonight" is left alone, since people say it in the daytime too. A Hub bar line about a busy night was heard in daylight
# (the user's play session, 2026-12-18).
NOW_NIGHT = [
    re.compile(r"(^|[.!?] )Quiet night\b"),
    re.compile(r"\bIt's a very busy night\b"),
    re.compile(r"\bNo sleep till dawn\b"),
]


def says(node):
    if isinstance(node, dict):
        for line in node.get("say", []):
            if isinstance(line, str):
                yield line
        for child in node.get("lines", []) + node.get("then", []):
            yield from says(child)


def night_gated(dialogue):
    return any(isinstance(c, dict) and c.get("night") == 1 for c in dialogue.get("lw_if", []))


class NightLinesTest(unittest.TestCase):
    def test_lines_that_say_it_is_night_only_play_at_night(self):
        found, wrong = 0, []
        for path in sorted((HERE / "content").glob("*.json")):
            pack = json.loads(path.read_text(encoding="utf-8"))
            for dialogue in pack.get("dialogues", []) if isinstance(pack, dict) else []:
                for line in says(dialogue):
                    if any(p.search(line) for p in NOW_NIGHT):
                        found += 1
                        if not night_gated(dialogue):
                            wrong.append(f"{path.name} {dialogue.get('id')}: {line}")
        self.assertGreater(found, 0, "the patterns no longer match any line")
        self.assertEqual([], wrong)


if __name__ == "__main__":
    unittest.main()

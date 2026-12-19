"""Fogmen have "no voice lines besides incoherent screaming" (kenshi.wiki/fogmen); the base game gives them eating sounds and "/WREE/!".
Every line of ours that a Fogman says must be wordless: screams, hums and sounds."""
import glob
import json
import re
import unittest
from pathlib import Path

HERE = Path(__file__).parent
SOUND = re.compile(r"^(?:/WREE/|w+r+e+|h*m+|m+|n+|h+n+|a+h+|schlp|\*[a-z ]+\*|\.\.\.)$", re.I)


def wordless(text):
    tokens = [t for t in re.split(r"[\s!?.,]+", text) if t]
    return bool(tokens) and all(SOUND.match(t) for t in tokens)


def says(line):
    yield from line.get("say") or []
    for then in line.get("then") or []:
        yield from says(then)


class FogmenScreamOnly(unittest.TestCase):
    def test_no_fogman_line_has_words(self):
        spoken = []
        for f in sorted(glob.glob(str(HERE / "content" / "*.json"))):
            pack = json.loads(Path(f).read_text(encoding="utf-8"))
            for d in pack.get("dialogues", []) if isinstance(pack, dict) else []:
                if "Fogmen" in (d.get("factions") or []):
                    spoken += [(d["id"], s) for line in d["lines"] for s in says(line) if not wordless(s)]
        self.assertEqual([], spoken)

    def test_the_rule_tells_a_scream_from_a_word(self):
        self.assertTrue(wordless("/WREE/! Hmmmm. *slurp*"))
        self.assertFalse(wordless("Pole. Pole is waiting."))


if __name__ == "__main__":
    unittest.main()

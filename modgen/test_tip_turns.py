import json
import unittest
from pathlib import Path

CONTENT = Path(__file__).parent / "content"


class TipTurnsTest(unittest.TestCase):
    def test_every_service_rumour_takes_its_turn(self):
        """Tips outrank ordinary bar talk, so each has to be marked or it is said over everything else again (#4042's log)."""
        found = [d for p in sorted(CONTENT.glob("*.json")) for d in (lambda x: x.get("dialogues", []) if isinstance(x, dict) else [])(json.loads(p.read_text(encoding="utf-8")))
                 if d.get("id", "").startswith("gb_rum_svc_")]
        self.assertGreater(len(found), 20)
        self.assertEqual([], [d["id"] for d in found if not d.get("tip")])


if __name__ == "__main__":
    unittest.main()

"""Lines that name something about the person spoken to must check it: heard in a player's log (Meitou issue #4353, 2026-12-29)."""
import json
import unittest
from pathlib import Path

HERE = Path(__file__).parent


def dialogues():
    def walk(node):
        if isinstance(node, dict):
            if "event" in node and "id" in node:
                yield node
            for v in node.values():
                yield from walk(v)
        elif isinstance(node, list):
            for v in node:
                yield from walk(v)
    for f in sorted((HERE / "content").glob("*.json")):
        yield from walk(json.loads(f.read_text(encoding="utf-8")))


def asks(node, cond, value, cmp=None):
    return any(c.get("cond") == cond and c.get("who") == "target" and c.get("value") == value and c.get("cmp") == cmp
               for c in node.get("if", []) if isinstance(c, dict))


class ListenerStateTest(unittest.TestCase):
    def test_a_slave_let_out_to_work_is_not_told_the_sentence_is_served(self):
        found = [d for d in dialogues() if d["event"] == "EV_PRISONER_FREE_TO_GO"]
        self.assertGreater(len(found), 4)
        self.assertEqual([], [d["id"] for d in found if not asks(d, "DC_IS_SLAVE", 0)])

    def test_only_somebody_with_a_pack_is_told_it_looks_heavy(self):
        lines = [(d["id"], line) for d in dialogues() for line in d.get("lines", [])
                 if isinstance(line, dict) and "That pack looks heavy. Let us lighten it." in line.get("say", [])]
        self.assertEqual(5, len(lines))
        self.assertEqual([], [i for i, line in lines if not asks(line, "DC_NUM_BACKPACKS", 0, ">")])


if __name__ == "__main__":
    unittest.main()

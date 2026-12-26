"""line_catalogue's pack texts and code_texts' placeholder numbering (no game data needed)."""
import unittest

import code_texts
import line_catalogue


class PackTexts(unittest.TestCase):
    CODES = {
        "atlas": {"places": {"Bad Teeth": {"region": "Okran's Pride", "known": "A Holy Nation town.", "explored": ["Paladins everywhere."]}},
                  "people": {"Alder Quill": {"id": "4077-LivingWasteland.mod", "epithet": "the quill", "about": "Writes things down."}},
                  "lines": [["", "The old empire starved, they say."]]},
        "jobDetails": {"Contract cn_x": {"title": "Alder Quill", "targetRecord": "4077-LivingWasteland.mod", "steps": ["Find him"],
                                         "reportState": "Alder Quill killed by player"}},
        "ownBar": {"landmarks": [{"line": "The squad opened a bar at {outpost}.", "page": "Bar opened", "kind": "bar"}]},
        "variables": [{"name": "Gate charm given"}],
        "rumours": [{"name": "General Jang killed by player"}],
    }

    def test_player_texts_are_listed_with_their_context(self):
        found = line_catalogue.pack_texts(self.CODES)
        for text in ("Bad Teeth", "Okran's Pride", "A Holy Nation town.", "Paladins everywhere.", "the quill", "Writes things down.",
                     "The old empire starved, they say.", "Alder Quill", "Find him", "Bar opened"):
            self.assertIn(text, found)
        self.assertEqual(found["Find him"], "pack jobDetails: steps")

    def test_ids_and_state_names_are_left_out(self):
        found = line_catalogue.pack_texts(self.CODES)
        for text in ("4077-LivingWasteland.mod", "Alder Quill killed by player", "Contract cn_x", "Gate charm given",
                     "General Jang killed by player", "bar"):
            self.assertNotIn(text, found)

    def test_named_holes_are_numbered(self):
        self.assertIn("The squad opened a bar at {0}.", line_catalogue.pack_texts(self.CODES))
        self.assertEqual(code_texts.numbered("To {fallen}, {name}. {fallen} again."), "To {0}, {1}. {0} again.")
        self.assertEqual(code_texts.numbered("At {town}", 2), "At {2}")

    def test_packs_replaces_old_pack_entries_and_keeps_the_rest(self):
        import json, os, tempfile
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "lw_codes.json")
            with open(path, "w", encoding="utf-8") as fh:
                json.dump(self.CODES, fh)
            entries = [{"text": "Find him", "context": "dialogue"}, {"text": "Gone now", "context": "pack atlas: known"}]
            texts = [e["text"] for e in line_catalogue.packs(entries, path)]
        self.assertEqual(texts.count("Find him"), 1)
        self.assertNotIn("Gone now", texts)
        self.assertIn("Bad Teeth", texts)


if __name__ == "__main__":
    unittest.main()

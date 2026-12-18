"""The committed content/x_atlas.json must be what gen_atlas.py makes from its sources.

It drifted once (found 2026-12-13): gossip written after the last run was missing (276 lines the Atlas never caught when overheard) and
retired Gate gossip was still listened for. After changing any gossip or _atlas.json, run `python3 gen_atlas.py`."""
import json
import os
import unittest

import gen_atlas


class GenAtlasTest(unittest.TestCase):
    def test_committed_atlas_matches_its_sources(self):
        with open(os.path.join(gen_atlas.CONTENT, "x_atlas.json"), encoding="utf-8") as fh:
            committed = json.load(fh)
        made = json.loads(json.dumps(gen_atlas.build(), ensure_ascii=False))
        self.assertEqual(committed == made, True, "content/x_atlas.json is stale: run python3 gen_atlas.py")


if __name__ == "__main__":
    unittest.main()

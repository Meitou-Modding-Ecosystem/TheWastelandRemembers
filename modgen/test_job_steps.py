import json
import unittest
from pathlib import Path

HERE = Path(__file__).parent

# Dialogue packages whose speakers live only in some towns (read from the game data, 2026-12-17: squads carrying the package or a
# character with it, and the towns that list those squads or belong to a faction listing them as residents). A quest step that only runs on one of them must say where to look
# (Geotanasy couldn't find "an Empire farmer" for Boss Simion, roadmap 2.109).
PLACES = {
    "Shek shopkeep": ["Admag", "Squin", "Last Stand"],
    "Cannibal Hunter": ["The Bastion", "World's End"],
    "slave shop trader": ["Slave Markets", "Eyesocket", "Stoat", "Heft"],
    "Holy Priest": ["Rebirth", "Blister Hill", "Stack"],
    "Holy Nation Paladin": ["patrol"],
    "Empire escaped slave": ["Mourn"],
    "Holy Nation escaped slave": ["The Hub"],
    "Shek Gate Guard": ["Admag", "Squin", "The Great Fortress", "Last Stand"],
    "Empire Farmer": ["farm shop", "Bark", "Stoat", "Heft", "Brink"],
    "swamper barman": ["Shark"],
    "Skeleton town resident": ["Black Desert City"],
    "Npc TOUGH Merc Basic 1": ["bar"],
    "Npc HIVER Worker - Complete Package": ["Hive Village", "Western Hive"],
}


def chains():
    for path in sorted((HERE / "content").glob("quest_chains*.json")):
        stack = [json.loads(path.read_text(encoding="utf-8"))]
        while stack:
            item = stack.pop()
            if isinstance(item, dict):
                if "id" in item and isinstance(item.get("steps"), list):
                    yield item
                stack.extend(item.values())
            elif isinstance(item, list):
                stack.extend(item)


class JobStepsSayWhere(unittest.TestCase):
    def test_a_step_with_speakers_in_few_towns_names_where_to_look(self):
        checked = 0
        for chain in chains():
            texts = chain.get("job_steps") or []
            for index, step in enumerate(chain["steps"]):
                if not isinstance(step, dict) or not step.get("narrow"):
                    continue
                for package in step.get("packages") or []:
                    if package not in PLACES:
                        continue
                    checked += 1
                    text = " ".join(texts[index]) if index < len(texts) else ""
                    with self.subTest(chain=chain["id"], package=package):
                        self.assertTrue(any(place in text for place in PLACES[package]),
                                        f"{chain['id']}: job step '{text}' names none of {PLACES[package]}")
        self.assertGreaterEqual(checked, 12)


if __name__ == "__main__":
    unittest.main()

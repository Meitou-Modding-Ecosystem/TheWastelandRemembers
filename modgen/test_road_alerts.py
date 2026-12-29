"""Every "Word on the road" message goes through the setting that mutes them (public #75, Strawma)."""
import re
import unittest
from pathlib import Path

CODE = Path(__file__).parent / "meitou/LivingWastelandMeitou"


class RoadAlerts(unittest.TestCase):
    def test_none_goes_round_the_setting(self):
        found = 0
        for path in CODE.glob("*.cs"):
            for statement in path.read_text(encoding="utf-8-sig").split(";"):
                if not re.search(r'"(Word on the road: |Word from \{)|The road finished them first', statement) or "PostRoadAlert(this" in statement:
                    continue
                if not re.search(r"PostShown\(|PostRoadAlert\(|Tell\(|Pending\.Add\(", statement):
                    continue
                found += 1
                self.assertRegex(statement, r"PostRoadAlert\(|road: |Settings\.RoadAlerts", f"{path.name}: {statement.strip()[:160]}")
        self.assertGreater(found, 15)


if __name__ == "__main__":
    unittest.main()

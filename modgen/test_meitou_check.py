import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

import meitou_check


class HandlersTest(unittest.TestCase):
    def test_new_dialogue_handlers_are_recognised_in_a_real_build_manifest(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "LivingWastelandMeitou" / "lw_codes.json"
            path.parent.mkdir()
            path.write_text(json.dumps({
                "variables": [], "takeItems": [],
                "favours": {"code": 27916, "alms": 27917, "almsQuote": 27919},
                "talk": {"code": 19104, "features": {}, "victory": 19114},
                "contractOffers": {"offer": 19422, "handin": 19423, "targets": ["fugitive"]},
                "jobDetails": {"cargo errand": {"cargo": {"code": 30800}}},
            }))
            _, conditions, effects = meitou_check.handlers(d)
        self.assertTrue({27919, 19114, 19422, 19423, 30800} <= conditions)
        self.assertIn(30800, effects)

    def test_handlers_work_after_single_folder_packaging(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "LivingWasteland"
            path.mkdir()
            (path / "LivingWasteland.mod").touch()
            (path / "lw_codes.json").write_text(json.dumps({
                "variables": [{"condition": 12000, "add": 12001, "set": 12002}],
                "takeItems": [],
            }))
            _, conditions, effects = meitou_check.handlers(directory)
        self.assertIn(12000, conditions)
        self.assertIn(12001, effects)

    def test_take_item_codes_count_as_conditions_too(self):
        # meitou_target adds a quantity gate (a condition on the take code) to each line that takes items; the helper answers it
        # (LwMod.RegisterTakes), so the check must not call it unhandled. It did, and failed every release build.
        with tempfile.TemporaryDirectory() as d:
            os.makedirs(os.path.join(d, "LivingWastelandMeitou"))
            with open(os.path.join(d, "LivingWastelandMeitou", "lw_codes.json"), "w", encoding="utf-8") as f:
                json.dump({"variables": [], "takeItems": [{"code": 18000, "item": "x"}]}, f)
            _, conds, effects = meitou_check.handlers(d)
        self.assertIn(18000, conds)
        self.assertIn(18000, effects)


class DialogueReviewTest(unittest.TestCase):
    def test_flags_built_conditions_and_relevant_words_without_making_them_errors(self):
        records = {
            "root": {"type": 18, "name": "fixture", "ref": {
                "conditions": [("condition", 10, 0, 0)],
                "my faction": [("96359-rebirth.mod", 0, 0, 0)],
            }},
            "condition": {"type": 31, "name": "", "ref": {}, "int": {"condition name": 1, "who": 0}},
            "line": {"type": 19, "name": "", "ref": {}, "str": {"text0": "Last night, stranger, I saw Aldric Roane."}},
        }
        report = meitou_check.review_context(records, {"camps": [{"name": "Aldric Roane"}]})
        self.assertEqual(["fixture"], report["relation compares speaker to their own faction"])
        self.assertEqual(["fixture"], report["silent-news faction attachment"])
        for label in ("stranger", "recent time", "named outlaw"):
            self.assertEqual(1, len(report[label]))
        self.assertNotIn("your outpost", report)


class CheckMatrixTest(unittest.TestCase):
    def test_moonscript_does_not_impose_manifest_load_order(self):
        manifest = Path(__file__).parent / "meitou" / "LivingWastelandMeitou" / "meitou.json"
        deps = json.loads(manifest.read_text()).get("dependencies", [])
        self.assertNotIn("pza.moonscript", [dep["id"] for dep in deps])

    def test_default_check_runs_all_supported_clients_and_compares_the_latest_references(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            meitou = root / "meitou"
            (meitou / "RefCheck").mkdir(parents=True)
            shutil.copyfile(Path(__file__).parent / "meitou/codex_check.sh", meitou / "codex_check.sh")
            for file, code in {
                "release_check.sh": 'printf "client %s\\n" "$@"',
                "RefCheck/check_versions.sh": 'printf "reference %s\\n" "$@"',
                "RefCheck/check_classes.sh": 'echo classes',
                "dotnet": 'out="${@: -1}"; mkdir -p "$out"; touch "$out/${out##*/}.dll"',
            }.items():
                path = meitou / file
                path.write_text(f"#!/usr/bin/env bash\n{code}\n")
                path.chmod(0o755)
            for name in ("LivingWastelandMeitou", "cache/0.17.3"):
                (meitou / name).mkdir(parents=True)
            (meitou / "cache/0.17.3/MeitouClient.dll").touch()
            previous = meitou / "cache/twr-steam-20261203cd3/LivingWastelandMeitou.dll"
            previous.parent.mkdir()
            previous.touch()
            (root / "test_meitou_target.py").write_text(
                "from unittest import TestCase\nclass Fixture(TestCase):\n    def test_compiler(self): pass\n")
            for name in ("detrope.py", "contractions.py", "listener_check.py"):
                (root / name).touch()
            (root / "content").mkdir()
            (root / "content/demo.json").write_text("{}")
            env = dict(os.environ, CACHE=str(meitou / "cache"), DOTNET=str(meitou / "dotnet"),
                       TWR_REQUIRE_ROLLBACK="1", TMPDIR=directory)
            env.pop("TWR_PREVIOUS_STEAM_BUILD", None)
            env.pop("TWR_PREVIOUS_STEAM_DLL", None)
            env.pop("TWR_GAME_DATA", None)
            env.pop("TWR_TALK_MOD", None)
            result = subprocess.run(["bash", str(meitou / "codex_check.sh")], env=env,
                                    capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn(f"Save rollback: helper 20261203cd3 ({previous})", result.stdout)
            self.assertEqual([line for line in result.stdout.splitlines() if line.startswith("client ")],
                             ["client v0.27.0", "client v0.26.0", "client v0.25.0", "client v0.24.5", "client v0.23.2", "client v0.17.3"])
            self.assertEqual([line for line in result.stdout.splitlines() if line.startswith("reference ")],
                             ["reference 0.24.0", "reference 0.23.2"])
            self.assertIn("passed (1 files)", result.stdout)
            (root / "test_never_listed.py").write_text("def test_written_for_another_runner(): pass\n")      # SWEEP.md: five files were never run
            result = subprocess.run(["bash", str(meitou / "codex_check.sh")], env=env, capture_output=True, text=True)
            self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
            self.assertIn("FAILED: test_never_listed", result.stdout)


if __name__ == "__main__":
    unittest.main()

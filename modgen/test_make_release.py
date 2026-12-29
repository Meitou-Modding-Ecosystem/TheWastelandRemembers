import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest import TestCase, mock
from zipfile import ZipFile

import make_release


class SteamReleaseTests(TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.out = self.root / "two words"
        (self.root / "BUILD_ID").write_text("20261125bp\n", encoding="utf-8")
        (self.root / "WORKSHOP_ID").write_text("3839368189\n", encoding="utf-8")
        (self.root / "CHANGELOG.md").write_text(
            "# Changes\n\n## Next build (not built yet)\n- Unreleased work.\n\n"
            "## Build 20261125bp (beta)\n- **A new feature.** The squad remembers it.\n"
            "  A continuation.\n- \x60Setting\x60 also works.\n\n## Build 20261125bo\n- Old note.\n",
            encoding="utf-8",
        )
        self.dll = self.root / "meitou/LivingWastelandMeitou/LivingWastelandMeitou.dll"
        self.dll.parent.mkdir(parents=True)
        self.dll.write_bytes(b"fixture")
        (self.root / "workshop_shots").mkdir()
        (self.root / "workshop_shots/preview.jpg").write_bytes(b"picture")
        for name in ("save-logs.sh", "The_Wasteland_Remembers_features.txt", "MODDER_API.md"):
            (self.root / name).write_text("- MeitouClient {meitou} (more)\n" if "features" in name else "", encoding="utf-8")
        (self.dll.parent / "meitou.json").write_text('{"gameVersion": ">=0.17.3 <0.48.0"}', encoding="utf-8")
        self.here = mock.patch.object(make_release, "HERE", str(self.root))
        self.here.start()
        self.addCleanup(self.here.stop)

    def fake_compile(self, args):
        self.assertIn("build_mod.py", args[1])
        fixture = Path(args[-1]) / "LivingWasteland"
        fixture.mkdir(parents=True)
        (fixture / self.dll.name).write_bytes(self.dll.read_bytes())
        (fixture / "_LivingWasteland.info").write_text(
            "<title>LivingWasteland</title><id>0</id>", encoding="utf-8")
        return SimpleNamespace(returncode=0)

    def test_stale_source_dll_is_rejected_before_the_builder_can_run(self):
        with mock.patch.object(make_release, "read_build_stamp", create=True, return_value="20261125bm"):
            with mock.patch.object(make_release.subprocess, "run", side_effect=self.fake_compile) as compiler:
                with self.assertRaisesRegex(SystemExit, "20261125bm.*20261125bp"):
                    make_release.main(["fake-data", "--out", str(self.out)])
                compiler.assert_not_called()
        self.assertFalse(self.out.exists())

    def test_source_check_does_not_allow_a_stale_copy_from_the_builder(self):
        with mock.patch.object(make_release, "read_build_stamp", side_effect=["20261125bp", "20261125bm"]):
            with mock.patch.object(make_release.subprocess, "run", side_effect=self.fake_compile):
                with self.assertRaisesRegex(SystemExit, "20261125bm.*20261125bp"):
                    make_release.main(["fake-data", "--out", str(self.out)])
        self.assertEqual([], list(self.out.glob("*.zip")))

    def test_the_manifest_says_which_build_it_is(self):
        manifest = self.root / "meitou.json"
        manifest.write_text('{"id": "LivingWastelandMeitou", "version": "0.1.0", "gameVersion": ">=0.17.3 <0.48.0"}', encoding="utf-8")
        make_release.stamp_version(manifest, "20261226dj")
        data = json.loads(manifest.read_text(encoding="utf-8"))
        self.assertEqual("0.1.20261226+dj", data["version"])
        self.assertEqual(">=0.17.3 <0.48.0", data["gameVersion"])
        with self.assertRaises(SystemExit):
            make_release.mod_version("dj")

    def test_the_upload_folder_can_name_the_uploading_pc(self):
        with mock.patch.dict(make_release.os.environ, {"TWR_STEAM_FOLDER": "C:\\TWR\\"}):
            make_release.workshop_files(self.out / "stage", "3839368189", "Note.", "Full.")
        vdf = (self.out / "stage" / "twr.vdf").read_text(encoding="utf-8")
        self.assertIn('"contentfolder" "C:\\TWR\\mods\\LivingWasteland"', vdf)
        self.assertIn('"previewfile" "C:\\TWR\\preview.jpg"', vdf)

    def test_without_a_picture_the_page_keeps_its_own(self):
        (self.root / "workshop_shots/preview.jpg").unlink()
        folder = self.root / "nopicture"
        make_release.workshop_files(folder, "3839368189", "", "[b]Build[/b]")
        self.assertNotIn("previewfile", (folder / "twr.vdf").read_text(encoding="utf-8"))

    def test_a_markdown_link_becomes_a_bbcode_link(self):
        _, full = make_release.workshop_notes("## Build 1x\n\n- **Works with [Supply Lines](https://example.com/?id=1).** Yes.\n", "1x")
        self.assertIn("[url=https://example.com/?id=1]Supply Lines[/url]", full)
        self.assertNotIn("](", full)

    def test_a_plain_build_heading_keeps_the_first_bullet(self):
        note, _ = make_release.workshop_notes("## Build 20261125bp\n- First.\n- Second.\n", "20261125bp")
        self.assertEqual("First.", note)

    def test_release_writes_the_upload_files_next_to_a_zip_with_the_same_build(self):
        with mock.patch.object(make_release, "read_build_stamp", create=True, return_value="20261125bp"):
            with mock.patch.object(make_release.subprocess, "run", side_effect=self.fake_compile):
                make_release.main(["fake-data", "--out", str(self.out)])

        stem = "TheWastelandRemembers_20261125bp"
        stage = self.out / stem
        vdf = (stage / "twr.vdf").read_text(encoding="utf-8")
        self.assertIn('"appid" "233860"', vdf)
        self.assertIn('"publishedfileid" "3839368189"', vdf)
        self.assertIn(f'"contentfolder" "{(stage / "mods/LivingWasteland").as_posix()}"', vdf)
        self.assertIn(f'"previewfile" "{(stage / "preview.jpg").as_posix()}"', vdf)
        # the whole note on one line (a first-bullet-only note reached Steam once, 2026-12-07), with no double quotes inside it
        change = next(line for line in vdf.splitlines() if line.strip().startswith('"changenote"'))
        self.assertIn("[*][b]A new feature.[/b] The squad remembers it. A continuation. [*]Setting also works.", change)
        self.assertIn("steamapps/workshop/content/233860/3839368189", change)
        self.assertEqual(4, change.count('"'))
        note = (stage / "change-note.bbcode.txt").read_text(encoding="utf-8")
        self.assertIn("[*][b]A new feature.[/b] The squad remembers it. A continuation.", note)
        self.assertIn("save-logs.sh", note)
        self.assertIn("steamapps/workshop/content/233860/3839368189", note)
        self.assertNotIn("Unreleased work", note)
        self.assertNotIn("Old note", note)
        with ZipFile(self.out / (stem + ".zip")) as archive:
            self.assertEqual(archive.read("mods/LivingWasteland/" + self.dll.name), b"fixture")
            self.assertIn(b"<id>3839368189</id>", archive.read("mods/LivingWasteland/_LivingWasteland.info"))
            # the item's preview picture: FCS sends the one named after the mod, SteamCMD the one the VDF names
            self.assertEqual(archive.read("mods/LivingWasteland/_LivingWasteland.img"), b"picture")
            self.assertEqual(archive.read("preview.jpg"), b"picture")
            for name in ("README.txt", "Features.txt"):         # the range comes from meitou.json, not typed by hand (it went stale)
                self.assertIn(b"- MeitouClient 0.17.3 to 0.47 (", archive.read(name), name)


class BuildIdTests(TestCase):
    def test_the_preview_picture_is_a_small_square_jpeg(self):
        """The one a release would carry. There's none while it's parked, and the public repo has none."""
        shot = Path(__file__).parent / "workshop_shots/preview.jpg"
        if not shot.exists():
            self.skipTest("no preview picture to pack")
        data = shot.read_bytes()
        self.assertEqual(b"\xff\xd8\xff", data[:3])
        self.assertLess(len(data), 1_000_000)

    def test_the_build_id_is_the_helpers_and_has_a_change_note(self):
        """A bump once left BUILD_ID empty, and only the packaging noticed (2026-12-26)."""
        here = Path(__file__).parent
        build = (here / "BUILD_ID").read_text(encoding="utf-8").strip()
        self.assertRegex(build, r"^\d{8}[a-z]{2}$")
        self.assertIn(f'HelperBuild = "{build}"', (here / "meitou/LivingWastelandMeitou/LwMod.cs").read_text(encoding="utf-8-sig"))
        self.assertIn(f"## Build {build}", (here / "CHANGELOG.md").read_text(encoding="utf-8"))

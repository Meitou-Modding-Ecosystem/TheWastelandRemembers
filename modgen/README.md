# modgen: the mod's source

How to build is in the [main README](../README.md). What is where:

| Path | What it is |
|---|---|
| `content/` | The words and the data: dialogue, outlaws, quests, rivals, titles. Format: the top of `content.py`. Style: `AUTHORING.md` |
| `locale/` | The interface's texts in other languages |
| `meitou/LivingWastelandMeitou/` | The C# code that runs in Meitou |
| `meitou/LivingWastelandMeitou.Tests/` | Unit tests |
| `meitou/LivingWastelandMeitou.WorldTests/` | Tests in small worlds, on Meitou's own DLLs |
| `interop/` | For other mod makers: the [API](interop/MODDER_API.md) and [what to know](interop/README.md) |
| `docs/` | Design notes behind a few systems. Written when they were built, so details have moved on |
| `CHANGELOG.md` | What changed in each build |
| `COMPATIBILITY.md` | Other mods: which work, and what was checked |
| `build_mod.py` | Builds `LivingWasteland.mod` from `content/` and your own Kenshi files |
| `make_release.py` | Packs the release zip |
| `test_*.py` | Tests for the build and the content. Run from this folder: `python3 -m unittest` |
| `record_ids.json` | Our records' ids. Saves depend on them, so never edit it by hand |
| `save-logs.sh` | Collects logs for a bug report on Linux and macOS. The release has a Windows one too |

Kenshi's own files are never in this repo.

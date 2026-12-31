# The Wasteland Remembers

Source for The Wasteland Remembers, a Meitou-only mod for Kenshi: a world that notices the player and remembers. Towns talk about what
really happened, outlaws react, rivals come back for the squad, towns hire bounty hunters, and the squad keeps its own record.

- Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3839368189
- **This branch (`beta`) is the source of the live Steam build,** 20261231dp. It's updated each time a build goes live. `main` can be behind.
- Needs MeitouClient 0.25.0 through 0.72.x. Tested on 0.25.0, 0.59.2 and 0.60.0.
- [Build changes](modgen/CHANGELOG.md#build-20261231dp-steam-release).
- [What's planned](modgen/ROADMAP.md). [Other mods it works with](modgen/COMPATIBILITY.md).
- **For other mod makers:** [the API](modgen/interop/MODDER_API.md) and [what to know](modgen/interop/README.md).

## Layout

- `modgen/content`: the dialogue, outlaws, quests, rivals and titles, as JSON.
- `modgen/meitou/LivingWastelandMeitou`: the C# code that runs in Meitou. Its tests are beside it.
- `modgen/*.py`: the build tools and their tests. They read Kenshi's files with `server/tools`.
- More in [modgen/README.md](modgen/README.md).

## Building

Kenshi's data files are never in this repo; the build reads your own copy.

```
python3 modgen/build_mod.py "<Kenshi folder>" --target meitou --single --out <out folder>
dotnet build modgen/meitou/LivingWastelandMeitou -c Release -p:MeitouDir="<folder with Meitou 0.17.3 DLLs>"
python3 -c "import shutil; shutil.copy2('modgen/meitou/LivingWastelandMeitou/bin/Release/net10.0/LivingWastelandMeitou.dll', 'modgen/meitou/LivingWastelandMeitou/')"
dotnet test modgen/meitou/LivingWastelandMeitou.Tests
dotnet test modgen/meitou/LivingWastelandMeitou.WorldTests -p:MeitouDir="<folder with Meitou's DLLs>" -p:MeitouTfm=net11.0
python3 modgen/make_release.py "<Kenshi folder>"      # the release zip (run from the repo root)
```

`MeitouDir` is a folder holding `MeitouClient.dll` (or `Meitou.Modding.dll`), `Meitou.Simulation.dll`, `Meitou.Core.dll`,
`Meitou.Data.dll` and `0Harmony.dll` from a MeitouClient release.

## Credits

VlcekM and the MeitouClient contributors; the Kenshi Wiki and kenshimap.com; Lo-Fi Games for Kenshi. Made largely with Claude Code. No code
from other mods is included.

## License

GPL-3.0-or-later (see [LICENSE](LICENSE)): you may copy, change and share this mod, as long as you credit it and release your version
under the same license, with its source.

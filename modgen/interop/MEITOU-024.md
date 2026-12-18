# Meitou 0.24 compatibility notes for TWR

## KenshiLua

Meitou 0.24 includes a KenshiLua compatibility runtime. TWR ships the C# helper and the FCS data. Its old Lua prototype stays retired, and neither the TWR helper nor its Lua API readout starts KenshiLua scripts. Moonscript’s optional `twr.read` exposes published text to packs.

The overlap to look for is a separate Lua mod that actually spawns bounty crews, starts crime response, records squad history or delivers the same encounter news. An engine bounty-spotted line and a TWR crew are distinct events. If two mods send a similar party after one incident, save the mod list and compare the result with TWR’s Bounty hunters or Stolen goods switch off. The investigation needs the name and version of the Lua mod that was active. No specific Lua mod conflict was reproduced in this review. [Meitou 0.24.0](https://github.com/VlcekM/MeitouClient/releases/tag/v0.24.0) · [Compatibility runtime](https://github.com/VlcekM/MeitouClient/pull/1494)

## LEAF and Building Variety

LEAF’s Workshop page documents `leaf.json` for garments and lists Meitou builds through 0.23.2 as tested. TWR’s Shek charm and Holy Nation beads are rigid `SetBoneMesh` attachments. Before shipping config, confirm that the Meitou LEAF build sees those separate attachments and supports bending the cord independently of the rigid charm. The published garment settings alone do not establish that. [LEAF Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=3846717847) · [Meitou bone meshes](https://github.com/VlcekM/MeitouClient/blob/v0.24.0/docs/modding.md)

Building Variety’s author lists the Swamp Round Hut and Swamp Duplex as houses. The outpost check uses a complete player-built shelter’s interior and a complete player-built indoor item with that shelter as its parent. It has no hard-coded shack name or building ID. The next live check is to complete a furnished hut, check its History and Atlas entry, then compare a raised platform with exterior furniture alone. Verify the actual parent and interior properties on one Meitou-only structure if the result surprises. The published building catalogue was checked here. The Workshop data was not mounted in the headless world. [Author’s building list](https://github.com/teppuM/BuildingVariety/blob/main/BUILDINGS.md) · [Building Variety Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=3846561746)

## Conditions for the remaining work

- **1.2** The native retention veto is already in the bs source. `PlatoonFates` forwards to `PlatoonRetention` for active TWR crews, hunting rivals and reprisals. Keep the older-client placement fallback.
- **1.5 and the rescue part of 2.22** A guard carrying an intruder out is insufficient evidence of a friendly rescue. Keep the rescue line pending a confirmed same-side rescue that reaches care.
- **2.5** Keep stolen-goods heat and witness memory. 0.24’s arrest changes affect spotting and target selection. They do not pair a theft receipt with a later criminal settlement for the same town.
- **2.9 and foreign character tags** TWR’s new tag preview touches its own markers. Any decision to use a Rivalry Core or Fiefdom tag as a claim or exclusion still needs the agreed ownership contract.
- **2.11** The current camp already changes its out-of-sight location and planned size with its activity. The next separate proposal is a native patrol that actually follows a route and reacts to caravans without duplicating the existing camp. Make the route and restoration testable before adding that behaviour.
- **2.25** Adding news still needs War Orchestration to publish the relevant reports.

## Meitou 0.24.1 (released 2026-11-28): what's new for TWR

Checked against the v0.24.0 and v0.24.1 sources (`docs/modding.md`, `docs/optional-fixes.md`, the file list). TWR's check passes on
0.24.1 (245 unit, 334 world, 0 missing references); the manifest range `<0.25.0` already allows it.

- **"Freed slaves stay free" (Meitou #1575, a Fixes setting, on by default).** In the original a slave set free walks back into the
  nearest cage of its owner's faction (the Holy Farm cage guards' `Cage Warden` package lists `Slave get in Cage` all day), and the cage
  locks behind it. Two things for us: Kindness can now see Rebirth's freed people actually leave and settle (play test it on 0.24.1);
  and the Rebirth cage flicker on 0.24.0 may be this same loop. Retest on 0.24.1 before sending `outreach/03-rebirth-held-flicker-issue.md`,
  and mention #1575 in it if it persists.
- **Lost-limb cries for every cut (`Bodies/LimbCut.cs`, internal).** The game's LOST_LEG / LOST_ARM line is now said for bites, the rack
  and worsening wounds too, not only blows and executions. Our 34 lost-limb dialogue lines fire more often; a few assume a fight ("It was a
  fair blow", "They took my arm!", "Take it out of their hide"). Give those a condition or a softer wording.
- **Settings pages (ours: 76 settings, a flat list on the Mods page).** `[Setting]` now has `SubGroup`, `VisibleWhen` (0.24.0),
  `Header = true` (a feature's switch with its settings folded under it), `Tab` (Graphics tabs) and `Look` (look presets). The 0.17.3 floor's
  `SettingAttribute` has none of them (Label, Hint, Min, Max, Step, Options only), so TWR can't use them while it builds against 0.17.3.
  Raising the floor to 0.24.0 would let every feature be a folded header row; that's the owner's decision (players on older Meitou).
- **Graphics overrides (`context.Graphics`).** A mod can lay values over the look (vignette, letterbox, film grain...) without touching the
  player's settings. A possible optional story touch: a brief letterbox when a rival arrives, or a soft vignette in the "Remembering..."
  moment. Off by default if ever done (vanilla-plus); floor-gated like the settings.
- **Post passes, lighting hooks, look presets, build-menu search (`BuildChoice`/`ChooseBuild`):** rendering and building UI; nothing TWR
  needs. Worth knowing for PZA's Post-FX work.

# TWR and other Meitou mods: the one place for compatibility

Everything about how TWR fits beside other Meitou mods: what each one does to TWR, what TWR does about it, where that lives in the code
and tests, and which version was read. Update this file whenever a mod is checked; don't start a new list elsewhere. The Workshop page's
"Plays well with" section (`WORKSHOP_DESCRIPTION.txt`) is the player-facing short form of the "Handled" rows.

## How a mod is checked
1. **Find it.** Workshop search (CLAUDE.md has the `curl` line): `[Meitou]` and `[MeitouClient]`, newest first. Note new mods and new
   versions of those below.
2. **Download it** anonymously: `DepotDownloader -app 233860 -pubfile <id> -dir <empty folder>` (retry if it fails at start-up).
3. **Read it.** `meitou.json` (id, version), the README, any source zip; decompile the DLL with `ilspycmd -p -r <Meitou DLL folder>`.
   Read to learn and to fit, never copy code.
4. **Check against TWR:** does it act through Meitou's systems (hits, commands, limb events) or write game state directly? Does it tag
   squads or platoons, or claim squads (`AutonomyOwner`, `Independent`)? Does it publish an API? Does it duplicate something TWR does?
   Does it rename or add factions (silent factions, talk)?
5. **Search this repo first** (`git grep -i <mod name>`): earlier sessions and the outside reviews may have covered it.
6. **Each fix gets a test that fails on the old code** (world test for engine-side code). Record the result in the table below.

## Status by mod
Status: **Handled** = TWR has code for it. **Fits** = read, nothing needed. **Watch** = fits on paper, look in a play test.
**Unread** = not read yet.

### Fights and bodies
| Mod (Workshop id) | Read | Status | What happens, and what TWR does | Code / tests |
| --- | --- | --- | --- | --- |
| Execution (3838346946) | 0.8.0, 2026-11-29 | Handled (since bm) | Finishing blows go through Meitou's own combat (`CombatHitSource.Execution`): they count as the squad's kills, once, and as executions for "the Headsman". | `Notoriety.cs` (OnHit), MEITOU_PORT "The Headsman" |
| Brutality (3838915159) | 18.0.0, 2026-11-29 | Handled (since bm) | Its cuts are drawn on top of the engine's hits; a limb lost counts once, paired losses both count. | limb look in `Notoriety.cs`, `LifecycleWatch.cs` |
| Sparring (3842016392) | 0.2.0 (API v1), 2026-11-29 | Handled | A spar between squadmates is training: its blows are sport (no rivals, heat or History), it starts no fight in the record, and a knock-out in a spar isn't "downed". Read through its public `SparringApi` by reflection. | `SparringLink.cs`, `ArenaLink.Sport`, `Notoriety.cs`; `SparringWorldTests` |
| Amputations / OperatingTables (3842289155) | 1.0.0, 2026-11-29 | Handled | A limb taken on its operating table (`1-`/`2-OperatingTables.mod`, patient in the bed) is "had an arm amputated" in History, counted once, with no scar against the town. Any other loss is the ordinary one. | `SurgeryLink.cs`, `Deeds.LimbAmputated`; `SurgeryWorldTests` (both limb paths) |
| Manual Combat (3843247570) | 2026-11-29 | Fits | Drives the engine's own melee for the controlled character: kills and fight ends are recorded as usual. | none |
| Kill Counter Port (3841647109) | earlier | Handled | Two kill tallies: TWR's panel row reads "Squad record" when it's loaded. | `PanelLines.RecordLabel` |
| Desolation System (3845650481) | 2026-11-29 | Watch | Combat perks through Harmony on combat timing. Its "Harvest" knock-out kills outright with no blow, so TWR may log that death as "died" rather than a squad kill. Not worth a fix unless seen. | none |
| Disarm Port (3841646137) | earlier | Fits | Fights that end without a kill. | none |
| Taunt Expansion Port (3841647315) | | Unread | Who fights whom; low risk. | |

### Prisoners, slaves and medics
| Mod (Workshop id) | Read | Status | What happens, and what TWR does | Code / tests |
| --- | --- | --- | --- | --- |
| SlaverMod Port (3845651170) | 2026-11-29 | Handled | A slave the squad owns is in the player's faction: not a squadmate in the record. | `OtherModsPeople.Runs` (`Notoriety.cs`); `OtherModsPeopleWorldTests` |
| Advanced Medic AI Port (3845649561) | 2026-11-29 | Fits | Sends your medics to people down nearby. Kindness credits only someone dying, once each, never someone the squad downed: no flood. | `KindnessWatch.Aid` |
| Persistent Prisoners, Struggle (3844431102, 3845651187) | earlier | Fits | Prisoners kept across loads; escapes. | none |
| Looter Limits (3842190882) | 0.1.0 (outside review, 2026-11-19) | Fits | Caps NPC looters; TWR has no looter code. A later idea: an aftermath rumour after a verified salvage. | none |

### Squads, towns and the world
| Mod (Workshop id) | Read | Status | What happens, and what TWR does | Code / tests |
| --- | --- | --- | --- | --- |
| Squad Autonomy Port (3844431127) | 2026-11-29 | Handled, Watch | It switches a squad's autonomy on with its own owner. TWR's Squads tab shows it as "Run by Squad Autonomy" and leaves its role and home alone (an off/on here would take the squad from it). | `SquadRoles.OtherOwner`, `RunBy`; `RoleCommandWorldTests` |
| Fiefdom (3843652260) | 0.5.4 out 2026-12-01 (0.5.1-0.5.4 not read yet: roadmap 1.31); 0.5.0 beta (GitHub teppuM/meitou-fiefdom 73b1319, 2026-11-30, read, not played), 0.4.0 and 0.3.1 on 2026-11-29 (0.1.9 on 11-25) | Handled, one gap (roadmap 1.28) | Runs its townsfolk as player-faction squads it marks `Independent` and tags `fiefdom`: kept out of the record, fights and rivals, and (new) out of the Squads tab. A relation change in it is a testing command only. 0.4.0 (needs Meitou 0.24.0+): job titles are display-only (Meitou's shown text; the real name TWR keys on is untouched); jailors cage downed hostiles in town cages, and with TWR's test feature "Prisoner cases" on, a notable one caught that way becomes a case like any the squad cages; freeing its own slaves gives no Kindness credit (no crime); hiring a townsperson into the squad is an ordinary recruit; its traders and caravan guards are its own squads; `FiefdomApi` (custom job kinds, lent squads) needs nothing from TWR. 0.5.0: town animals live in a per-town animal squad it marks `Independent` and tags `fiefdom` (as its townsfolk), so TWR's animal memorials and records skip them (a companion settled in town and later killed gets no memorial). Visitors are its own NPC groups on its package `3-Fiefdom.mod`; caravan traders and guards now travel between towns at run speed. On Meitou 0.24.4 it registers an inventory access filter (town slaves' Inventory row, no theft) and a map marker filter (hide its residents): TWR registers neither today; 2.40's map tint and theft watch must chain with them. **Gap, older than 0.5.0 but more visible now:** TWR's bounty crews and reprisals choose their start point and target from every player-faction person (`Pursuit.Players`, `NearestPlayer` in `Hunters.cs`), so they can go after a Fiefdom caravan, guard or resident instead of the squad; a few other systems (lookout calls, criers, camp proximity, raid hits) don't skip its people either. | `OtherModsPeople.Runs`, `SquadRoles.Refresh`; `RoleCommandWorldTests`, `OtherModsPeopleWorldTests` |
| Kenshi Ultimate Overhaul (3837593428) + KUO Kenshi Races (3846534197) | 3.1.2 / 1.0.2, 2026-11-29 | Handled | Its war layer runs raids, so TWR's harassment raids stand aside; the Atlas follows its town takeovers; our panel moves off its CHRONICLE box. Through Kaizo it renames the vanilla Cannibals "Painted Tribe" and adds three cannibal tribes the player can ally with: they stay silent (silent factions are matched by record too), and their kills still count towards "Eater-Killer" (`FactionAliases`). Its wars change relations between nations, never with the player. | `Raids.KuoWars`, `Atlas.cs`, `StatsPanel.KuoBoxLikely`, `NewsAskRules.NoConversationNews`, `FactionAliases` (Deeds.cs); `GossipMemoryTests`, `DeedsTests` |
| Bathhouse (3848783775; GitHub Meitou-Modding-Ecosystem/Bathhouse) | 0.1.71, released 2026-11-30 (release branch 8fe6175; docs and changes since 0.1.51 read, not played) | Fits | Customer groups are squads it spawns (tag `bathhouse.customers.<n>`, `ModSpawned`) from factions not hostile to the player, so TWR's lookouts (hostile factions only) don't call them out; Fiefdom residents now come too. A rowdy guest's brawl (TEMP_ENEMY, never the faction) is an ordinary fight to TWR. A soak clears status effects whose tone is Bad: TWR's Grieving and Old wound are Neutral, so they stay. Bathers now undress into lockers, each piece marked in `ItemInstance.ModTag` (an earlier mark kept behind it); TWR tags only warrants and usable items, never worn clothing, so nothing collides. Taking a marked piece from a locker is a theft Bathhouse judges itself; TWR's theft heat ignores the player's own storage. Massage beds are closed to every faction; Ask for news skips anyone in a bed. Task types 4401-4408 don't clash. Needs Meitou 0.24.4+. | none needed; roadmap 2.41 |
| Rent & Ruin (3840556699) | 0.2.0, 2026-11-29 (0.1.2 on 11-19) | Handled | Its debt collectors (faction `101-RentAndRuin.mod`) come back weekly, bigger when beaten: never made TWR rivals. A rented town house isn't an outpost. Collectors taking a keepsake breaks nothing (keepsakes aren't tracked after they're given). Its dialogue codes 4100-4113 don't clash. | `RivalRules.AnotherModsCrew`, `Rivals.cs`; `RivalRulesTests`, `LeaveAloneWorldTests` |
| Radiant Quests (3845587706) | 0.11.1 (11-25), 2026-11-29 | Fits | Tags only untagged platoons (shared `ModTag`); TWR never overwrites another mod's tag. Plans to send quest news to TWR's Report API. Not compatible with Guild & Quests (its own note). | `Pursuit.Mark` (`Hunters.cs`) |
| Dynamic Wasteland Port (3845650554) | 2026-11-29 | Watch | Nations, conquest, marches: the same kinds of change TWR follows for KUO and vanilla. Look at History when a town changes hands. | `Atlas.cs`, `Marches.cs` |
| Building Variety [BETA] (3846561746) | 0.2.0 (GitHub teppuM/BuildingVariety 73a8366, 2026-11-29, BUILDINGS.md read; its data is not in the repo), 0.1.2 | Fits; check 0.2.0 in play | Its houses count as shelters. 0.2.0 adds the Outpost Tower (Outpost s-III) and Outpost Citadel (s-IV), round outposts with cellars (cellars need Meitou 0.24.0+). TWR counts a top-level building with an interior as a shelter (`OutpostMemories.IsShelter`), so both should become remembered outposts; a cellar on a child site isn't counted twice. Check one in play: a finished Tower with a bed in its cellar becomes a remembered outpost. Its next sets (Hiver, Skeleton, HN/UC/Shek) need the same look. | `OutpostMemories.IsShelter` |
| Storage, "Kenshi Storage" (Mazal; Workshop 3848810521; GitHub Meitou-Modding-Ecosystem/Storage, released 2026-11-30) | 0.1.17 (docs read, not played) | Fits | A storehouse with filters, up to three haulers and a hauling network over the player's own storages and machines within 1500 m. It moves only the player's goods, so TWR's "Towns miss stolen goods" never sees a theft from it (takes from the player's own containers don't count). Task-type block 5100-5199: no clash. Whether the storehouse counts as an outpost shelter depends on its record having an interior: check in play. | none |
| Animal Behaviors (Mazal; framework for Husbandry, released 2026-11-30) | 0.2.1 (README read) | Fits | Animal sexes, a shared list of supported animals, and a Hitched job (4901) at hitching posts. A hitched animal is still in the squad, so TWR's animal companions are unchanged. | none |
| Husbandry (Mazal; GitHub Meitou-Modding-Ecosystem/Husbandry; depends on Animal Behaviors) | not read (0.11.17 out 2026-12-01, up from 0.8.4) | To check | Animal breeding and keeping. Check against TWR's animal companions (births, deaths, named animals) in roadmap 1.31. | none yet |
| Town Furniture Variety (3847396949) | 1.0.0, 2026-11-29 | Fits, Watch | Data only: props in town furniture. Needs Lolu Table Figures (3326328454) and Little Garden (2941508677). In a tester's game (2026-11-29, Meitou 0.24.3) three of its models were missing and Meitou crashed on the title screen: a Meitou race in `WorldObjectRenderer.Update` (line 968 reads the mesh and object warning lists unlocked while a loader thread adds to them). Not TWR's; turned off for that playthrough. | none |
| Town Walls (3841152034) | | Unread | Player walls and the outpost's "first wall"; low risk. | |
| NUE (GitHub) | 2026-11-25 | Handled | Its inventory took FCS slot 11 (our neck slot): TWR falls back to a Secondary section. Its HUD may hide our panel lines. | `Trophies.AddSlot`; `NeckSlotWorldTests` |

### Talk, quests and tie-ins
| Mod (Workshop id) | Read | Status | What happens, and what TWR does | Code / tests |
| --- | --- | --- | --- | --- |
| Level Up Notify Port (3841647147) | 2026-11-29 | Handled | Its skill-up notices replace TWR's (one notice per level). | `Notices.LevelUpNotifyLoaded` |
| Dialogue Unframed (3842473463), Who Is Talking (3834157341) | 2.1.0 / 2026-11-29 | Fits | They restyle and place the dialogue that's there; "Heard any news?" stays. | none |
| Guild & Quests, Quest Log & Town Map, Raid Commander, Recap | earlier | Handled | Integrated: ranks, seals, beaten raids, outlaws and moments show where they belong. Check each update. | see HANDOFF |
| Proving Grounds | earlier | Handled | Arena bouts are sport (no heat, no rivals from the ring); wins become news. | `ArenaLink.cs` |
| Rivalry Core (The Ashen Hand and others) | 0.6.8 | Handled | One hostile party at a time, whichever mod sends it; party claims. | `RivalryLink.cs` |
| PZA's Cat Crawlers & Bar Games / MeitouMinigames | 0.3.0, repo checked 2026-11-29 | Fits, Watch | No blows, no crimes, its own save. Our wishes (it reports big moments to TWR, a small read API for titles and bar gossip) were sent to PZA on 2026-11-25 (OUTREACH.md); the repo has nothing for TWR yet. | none |
| Meitou Transport | earlier | Handled | Rides and voyages count in the record. | |
| MeitouMoonscript (PZA) | earlier | Handled | Must load above TWR (launcher: Arrange); described under Troubleshooting. | |
| Cats and Banking | earlier | Watch | Price checks see only the selected character's purse: say so on the Workshop page. | none |
| Quests & Contracts Port, Wanted Map Port, Happy Families Port (3845651071, 3844431147, 3845650757) | earlier | Fits | Contracts, bounties on the map, relationships. | none |

## Play-testing them beside TWR
Too many new mods at once makes a problem hard to trace. Turn on one group per session, press **Arrange** in the launcher, check the Mods
page has no red "Will not load" lines, play 20-30 minutes, then **Save logs for a bug report** (the log lists every loaded mod).
- **A, fights and bodies:** Brutality, Execution, Sparring, Manual Combat, Amputations, Kill Counter, Disarm.
- **B, prisoners and medics:** SlaverMod, Persistent Prisoners, Struggle, Advanced Medic AI.
- **C, towns and the world:** KUO (+ Kaizo Expanded, UWE, the UWE-Kaizo patch, optionally KUO Kenshi Races), Fiefdom, Rent & Ruin,
  Dynamic Wasteland, Building Variety.
- **D, talk and squads:** Guild & Quests or Radiant Quests (not both), Quest Log, Raid Commander, Recap, Who Is Talking, Dialogue Unframed,
  Squad Autonomy, Level Up Notify.
The quickest check of this round's fixes: KUO, Sparring, Squad Autonomy, Fiefdom, Rent & Ruin, Amputations and Level Up Notify together.

## Earlier work this replaces
- `proposals/round3/WORKSHOP-COMPATIBILITY.md` and its patch (outside review, 2026-11-19, against build bc; carried again in
  `proposals/round5`): Sparring, Amputations, Rent & Ruin, Looter Limits. **Never merged; superseded** by the 2026-11-29 work above, which
  takes the same decisions (spars are training, surgery is not a town's doing, collectors are never rivals, matched by record) without its
  Harmony hook into Amputations' private method. Its memorial-killer fix had already landed separately ("A squadmate's memorial no longer
  names a killer who wasn't one").
- HANDOFF's "Other mods checked" and "Compatibility notes found" entries: their findings are in the table above.
- `COMPAT_TEST_LIST.md` (2026-11-29): folded into this file.

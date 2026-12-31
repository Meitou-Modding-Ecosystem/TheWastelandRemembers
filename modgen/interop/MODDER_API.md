# The Wasteland Remembers: API for other Meitou mods

The Wasteland Remembers (from build 20261115aj) has a small public class other mods can read and call, so mods can work together without
depending on each other. Find it by reflection; if the mod isn't installed you get null and carry on.

```csharp
static readonly Type? Wr = AppDomain.CurrentDomain.GetAssemblies()
    .FirstOrDefault(a => a.GetName().Name == "LivingWastelandMeitou")
    ?.GetType("LivingWasteland.MeitouMod.WastelandApi");

static object? Call(string name, params object[] args) => Wr?.GetMethod(name)?.Invoke(null, args);
static object? Get(string name) => Wr?.GetProperty(name)?.GetValue(null);

// examples
bool there = Wr is not null && (bool)(Get("Ready") ?? false);
double heat = (double)(Call("Heat", "Squin") ?? 0.0);
Call("AddHeat", "Stack", 24.0, "unpaid loan");          // Stack now hunts the player; its bounty crews do the rest
```

Assemblies load in any order, so look the type up on first use (in a tick), not in your mod's Initialize. Call from the game thread (a
system tick, a dialogue condition or effect). Nothing throws: before a game is loaded the reads come back empty and the writes return
false (`HostGuests` is the exception: it works at any time). Only plain types are used: strings, numbers, bools, and lists of string-keyed dictionaries. Positions are world units on the map
(x, z).

`Version` goes up when something is added. Nothing is removed and nothing changes meaning, so check `Version >= n` for what you need.

## Versions 1 to 11

| Member | What it does |
|---|---|
| `int Version` (const) | 11 (11 and 10 from build 20261231dp, 9 from the build after 20261222dh, 8 from build 20261214cw, 7 from build 20261208cq, 5 from the build after bm, 4 from build 20261117at, 3 from build 20261116ap, 2 from 20261116ak, 1 before) |
| `string Build` | The mod's build id, e.g. `20261115aj` |
| `bool Ready` | A game is loaded and the mod is running |
| `double Heat(string town)` | How much a town has it in for the player, 0 to 40. 0 when unknown or the Town heat setting is off |
| `string HeatTier(string town)` | `quiet`, `noticed` (6+), `wanted` (14+), `hunted` (24+: the town may hire bounty hunters) |
| `IReadOnlyList<IReadOnlyDictionary<string, object>> HeatTowns()` | Every town with heat: `Town`, `Faction`, `Heat`, `Tier`, and (version 4) `Node`, its stable id |
| `bool AddHeat(string town, double amount, string reason)` | Adds heat in a town (its name as the game shows it). Fades like crime heat, half every three game days. Clamped to 0 to 40; 24 makes it hunted. The reason goes to the log |
| `bool Forgive(string faction, double amount, string reason)` | Takes heat off every town of a faction (a pardon, a paid debt) |
| `IReadOnlyList<...> Rivals()` | Rivals the player has been told about: `Name`, `Faction`, `Phase` (`recovering`, `hunting`, `dead`, `jailed`, `lost`), `X`, `Z`, `Returns`, `Wins`, `PursuitPaused` (bool, optional on older builds) |
| `IReadOnlyList<...> Hunts()` | Everyone out hunting the squad now: `Kind` (`bounty crew`, `reprisal`, `rival`), `Name`, `X`, `Z` |
| `bool HuntUnderway()` | Someone sent by this mod is hunting the squad right now |
| `bool SendsHunters` | This mod may send hunters (bounty crews, reprisals or rivals are on). If your mod has hunters of its own, hold back while this is true so the player isn't hunted twice over |
| `IReadOnlyList<string> SquadTitles()` | Title ids held by the squad or any member (e.g. `narko`) |
| `IReadOnlyList<...> Titles(string character)` | **Version 5.** One squad member's titles, by their name as the game shows it: `Id`, `Name` (as the record shows it, e.g. `the Hard Hand`), `Squad` (true for a title the whole squad holds). Their own first, in the order earned. Empty for someone TWR doesn't know |
| `bool Note(string text)` | Writes a line to the squad's History tab |
| `bool Moment(string caption, string place, int weight)` | Sends a moment to BeatTheCount's Recap through this mod's link (weight 0 to 100). False when Recap isn't installed |
| `bool Report(string kind, string place, string faction, string text, int weight, string source)` | **Version 2.** Something happened in the world; towns near it talk about it. Kinds with a line of their own (leave `text` empty): `town-fell`, `siege-began`, `siege-broken`, `raid-sent`, `garrison-grew`, `town-short`, `caravan-lost`, `warlord-fell`, `warlord-rose`; any other kind needs a `text`. `place`: a town's name as the game shows it; `faction`: a faction's name or empty; `weight` 0 to 100 (the weightiest live news is talked about; 60+ is also posted when the squad hears it); `source`: your mod's id. The same kind at the same place within 12 game hours is taken once, whoever reports it. False (reason in the log) for an unknown town, nothing to say, a repeat, or the setting off |
| `bool ReportAtNode(string node, string kind, string faction, string text, int weight, string source)` | `Report` for one exact town, by its stable id (`town:<InstanceId>`, from `TownNode` or a `TownSite`'s `InstanceId`) instead of its name. Use it when you have the site: it can't miss on a renamed or translated town |
| `bool SendHunters(string town, string reason)` | **Version 3.** A town sends a bounty crew after the squad now, for your reason (an unpaid loan, a broken contract), whatever its heat. The crew sets out within a few game seconds, tracks the squad wherever it is and is beaten once nobody in it is left standing; with Rivalry Core installed it waits its turn for the one hostile-party slot, a game day at most. False when the Bounty hunters setting is off, the town is unknown, or that town already has a crew out or asked for |
| `bool LeaveAlone(string name, string faction, string source)` | **Version 3.** A character your mod named (a war leader, a raid captain): TWR never makes it a rival or renames it. By name and faction as the game shows them; an empty faction covers the name in any faction. Saved with the game: call it when you name the character. The game's own named characters are always left alone. |
| `bool LeaveAloneId(ulong lastingId, string source)` | **Version 6.** As `LeaveAlone`, by the character's Meitou lasting id (0.23+: `world.LastingIds.GetOrGive(character).Value`), which survives renames, saves and unloads. False for 0, one already marked, or before a game loads |
| `double StrikableAfter(string outlaw)` | **Version 6.** From when your mod may strike a named outlaw's camp (`HideoutStruck`), in game hours: 7 game days after they rose (a successor's takeover, else the game's start) and 30 game days after the last strike by another mod, whichever is later. -1 when never (dead, jailed, the player's) or the name is unknown. Time only |
| `string StrikeAnswer(string outlaw)` | **Version 6.** `yes`, or why not: `dead`, `jailed`, `players`, `unknown` (never); `not-known` (the squad hasn't heard of them), `too-soon`, `cooldown`, `wounded`, `story` (their men are out after the squad). On anything but `yes`, don't ask about that outlaw again for a game day |
| `IReadOnlyList<...> Outlaws()` | **Version 4.** TWR's named outlaws: `Name`, `Faction`, `Status` (`alive`, `succeeded`: dead or jailed and one of the gang runs it now, `dead`, `jailed`, `joined`: the player's now), `Successor` (who runs the gang now, or empty), `Mood` (`raiding`, `lying-low`, `gathering`, `wounded`; empty when nobody runs it), `Bounty` (cats, grown while raiding), `Regions` (home BIOME_GROUP ids, comma-separated), `HasCamp` / `CampX` / `CampZ` (a live camp, with "Moving outlaw camps" on), `Known` (the squad has heard of them) |
| `string OutlawAt(float x, float z, float within = 2000)` | **Version 4.** The outlaw (or successor) whose ground a map point is on or nearest, within `within` world units; empty when none |
| `bool HideoutStruck(string name, string by, bool bloodied, string source)` | **Version 4.** Your band struck an outlaw's camp: the outlaw lies low (or licks its wounds), as after the squad's blows, and no reprisal comes after the squad. False for an unknown or dead outlaw |
| `string TownNode(string town)` | **Version 4.** A town's stable id `town:<InstanceId>` (unchanged when a town is taken over and renamed), from its name; empty when unknown |
| `IReadOnlyList<...> TownImpacts(long sinceSeq)` | **Version 7.** What the squad did to towns since `sinceSeq`, oldest first, for economy mods: keep the newest `Seq` you read and pass it next time (0 the first time). Rows: `Seq` (long), `Hours` (game hours), `Kind` (`goods_taken`: goods taken from a town's shop or store, any value, seen or not; `townsfolk_downed` / `townsfolk_killed`: one of the town's own people, by the squad or its hired blades, not in an arena bout), `Node` (`town:<InstanceId>`), `Town`, `Faction` (the goods' owner, or the town's), `Item` (record id; empty for townsfolk), `Units` (int; 1 per townsperson), `Value` (double, base value in cats; 0 for townsfolk), `Seen` (bool). Goods off bodies, the squad's own goods, ruins and the wilds are left out. Not saved: a loaded game starts empty; the newest 512 are kept. Count each event once if you also read another economy's ledger |
| `long TownImpactsLatest` | **Version 7.** The newest `Seq` given out so far (0 before the first): pass it to `TownImpacts` to skip what came before you started reading |
| `bool Teaching(ulong teacher, ulong learner, string skill, double seconds, string source)` | **Version 8.** One squad member taught another `skill` (as the skills screen names it, e.g. `Weapon Smith`) for `seconds` of game time (more than 0, at most 3600 a call; report as it goes, e.g. once a game second). Both by Meitou lasting id. The record counts hours teaching and learning ("Time spent", titles such as the Teacher). Reports about anyone not in the player's squad are dropped |
| `bool Graduated(ulong teacher, ulong learner, string skill, string source)` | **Version 8.** The learner has learned all the teacher can give in `skill`: a History line and one more apprentice for the teacher (the Mentor) |
| `bool MasterLesson(ulong student, string master, string skill, string place, string source)` | **Version 8.** A squad member took a lesson in `skill` from a master (`master` is their name; `place` a town name or empty): a History line (don't also call `Note` for it) and a lesson counted for the student (the Master's Pupil) |
| `bool HostGuests(string tagPrefix, bool barTalk, string source)` | **Version 9.** Squads whose shared tag (`Platoon.ModTag`) starts with `tagPrefix` are your mod's guests: TWR keeps its hands off them. See "Your mod's guests" below |
| `IReadOnlyList<...> TitlesOf(ulong lastingId)` | **Version 10.** As `Titles`, by the character's Meitou lasting id, the best first, with `Rank` (1 is best) and `Suffix` (ready to put after a name) as well |
| `bool PostJob(string id, string title, string giver, string place, string objective, string reward, string source)` | **Version 11.** Shows your mod's job in the squad record's Jobs tab, or updates the one you posted under this id. See "Your mod's jobs" below |
| `bool CloseJob(string id, string source)` | **Version 11.** Takes your job off the tab. False when `source` has no job of this id there |
| `IReadOnlyList<...> News(long sinceId)` | **Version 9.** The live news newer than `sinceId`, oldest first (0 for all): `Id` (long), `Hours` (double, game hours), `Kind`, `Place`, `Node` (`town:<InstanceId>`, or empty), `Faction`, `Text` (as the towns say it), `Weight` (int, 0 to 100), `Source`, `Heard` (bool, the squad knows). See "Reading the news" below |

For pursuit dialogue, skip a rival before ranking candidates when
`row.TryGetValue("PursuitPaused", out var paused) && paused is true`.
A captive rival, a captive party member or a party faction mismatch can suspend pursuit.
The phase stays `recovering`. Ordinary recovery is unpaused. A false or missing flag alone
does not mean the rival is hunting. Check `Phase` too. The flag reflects the last
rival check and is rebuilt after loading.

## Your mod's guests (version 9)

`HostGuests("your.mod.guests.", true, "your.mod")` tells TWR that every party whose shared tag (`Platoon.ModTag`) starts with that text is
visiting your mod's place. For as long as a party carries the tag, TWR leaves its orders and tag alone and keeps it out of Ask for news,
lookout calls, guest beds and its barks: they don't say them, and passers-by don't start on them. Clear the tag when they go and they're ordinary people again.

- `barTalk`: true lets them still say TWR's bar talk while one of the squad is in the same building. It's off for a hostile guest, one in a
  fight or asleep, and when the player has bar talk off. TWR adds no voice to anyone: a guest speaks when their squad's dialogue package has
  bar lines. Most caravans, drifters, nomads, mercenaries, guards and hivers have some. A few squads don't, like the Shek bar warriors.
- Call it whenever you like, before a game is loaded too, and on every start of the game: it holds until the game is closed, and nothing is
  saved. Parties that are already there, from a save or marked later, are picked up within a few seconds.
- Calling it again is harmless. The last `barTalk` for a prefix counts, and when two prefixes fit a tag, the longer one does.
- End the prefix with a dot, so `your.mod.guests.` can't match someone else's `your.mod.guestsomething`. Use one prefix for all your guests, not one
  for each party.
- False, with the reason in the log, when the prefix is empty, under 8 characters (spaces don't count) or TWR's own (`lw:`), or on Meitou
  before 0.21, which has no shared tag. This is the one write that works with no game loaded.
- Bathhouse's customers and House of Pancakes' guests are known already and never join bar talk, whatever another mod asks.
- The tag is the shared one, so another mod can overwrite it. `Platoon.ModTags` isn't read.

## Reading the news (version 9)

`News(sinceId)` gives what the towns can talk about right now: reports from other mods (`Report`) and TWR's own, like a town changing hands or
an outlaw caught. It covers live news only, not the rumors written into dialogue.

- **Skip your own.** `Source` is what the reporter passed to `Report`. TWR's own start with `TWR` or `twr.`.
- **Live only.** News stops being live after 7 game days (21 for a fallen leader). The board holds 40 pieces, so a busy week can push old ones out
  sooner. Kinds the player switched off in the settings are left out, and come back with their old `Id` if switched on again.
- **`Heard` can change** after you first read a row. Read from 0 again when you need it fresh. It's a short list.
- **`Id` belongs to the save.** Ids only go up while a game runs, and they're saved with it. Load an earlier save and the ids after it are given
  out again, to other news. A reader that keeps its last id through a load would miss those. Either keep your last id in your own save data,
  so both go back together, or start from 0 after every load and in every new game.
- Some of TWR's kinds carry a key after a colon (`memorial:...`, `custody:...`). Compare the part before the colon, and don't show a kind to
  the player. `Node` can be empty: news from the squad's own outposts, or from the open road, has no town.
- Empty before a game is loaded, and until TWR's first pass after a load.

## Your mod's jobs (version 11)

`PostJob` puts a job in TWR's Jobs tab so players find it with the rest. It's display only: TWR never pays, times, fails or saves it, it has
no Dismiss button, and it doesn't count toward TWR's job limit. Your mod does all of that.

- `id`, `title` and `source` are needed; leave the rest empty and their lines are left out. `source` is your mod's file or its name. It owns
  the job (nobody else can update or close it) and the tab shows it as "From the mod ...", without `.mod`.
- At most 5 jobs a source. A title is cut at 80 letters, `giver`, `place` and `reward` at 100, `objective` at 240 (two lines in the window).
- Posting the same thing again is harmless and isn't logged. New posts, updates, closes and refusals are.
- The list is emptied when a game loads or a new one starts. Until the new game's first tick `PostJob` returns false: try again next tick, and
  post your open jobs once it returns true. Do it from a tick, not from your own "world ready" call.
- When a job is done, `CloseJob` it and send a line to History with `Note(...)`.

```csharp
api?.GetMethod("PostJob")?.Invoke(null, ["rot.parcel", "A parcel for the Grayflayers", "A Grayflayer", "The Drowned Rat, outside Rot",
    "Keep it hidden for two days. Someone may come asking.", "1,000 cats", "threeleggedbonedog.mod"]);
```

## Ideas it's meant for
- A bank or a debt: on a missed payment, `SendHunters(town, "unpaid loan")` sends a crew now; `AddHeat(town, 24, "unpaid loan")` makes
  the town hunted, and it hires crews at its own pace. `Forgive(faction, 24, "debt paid")` cools it off.
- Named leaders of your own: `LeaveAlone(name, faction, "your.mod")` when you name one, so TWR never turns it into a rival.
- A war or an economy mod: `Report("town-fell", "Okran's Shield", "United Cities", "", 80, "dustlife")` and the towns near it talk
  about it; the squad hears it when it comes within reach (History, the Atlas's News section, Recap).
- A faction that grows or rebuilds: `Note(...)` and `Moment(...)` put it in the player's story; `HuntUnderway()` and `SendsHunters` keep
  two mods from sending hunters at once.
- A tavern or an inn: `HostGuests(...)` when your mod starts, so its guests are left in peace but still talk, and `News(...)` for what they
  talk about.
- Anything that wants to react to the player's reputation: `HeatTier(town)`, `SquadTitles()`.

Questions or requests for more: ask in The Wasteland Remembers' thread on the Meitou Discord.

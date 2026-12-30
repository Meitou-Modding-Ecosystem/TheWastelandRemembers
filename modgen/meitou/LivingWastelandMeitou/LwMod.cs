// Living Wasteland, Meitou side: the quest helper. Built against the Meitou 0.17.2 release files (see modgen/MEITOU_PORT.md).
//
// What it does: keeps the quest and contract state that the Kenshi build keeps in BFrizz variables. The data mods (built with
// `build_mod.py --target meitou`) ask for it through dialogue condition and effect CODES; lw_codes.json (next to this DLL, written by the
// build) says which code is which variable or item:
//   condition CONDITION_BASE+n  compare variable n with the value           (check.Compare: compare by 1 '<', 2 '>', else '==')
//   condition capCondition      the open-job counter is below the cap set on the settings page
//   effect    SET_BASE+n        set variable n to the value
//   effect    ADD_BASE+n        add the value (may be negative) to variable n
//   effect    TAKE_BASE+m       take `value` units of item m from the conversation's target (the player character)
// State is per world, saved in the mod's sidecar save data, and part of the state hash. Every change is written to log.txt, the
// job-cap messages are posted in game, and F10 > "Wasteland Remembers: quests" lists what you hold. It also fires bar talk (BarTalk.cs).
using System.Runtime.CompilerServices;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>A play-test build (compiled with PLAYTEST) switches the test features the session should cover on by default; the release keeps them off.</summary>
public static class PlayTest
{
#if PLAYTEST
    public const bool On = true;
#else
    public const bool On = false;
#endif
}

/// <summary>the Squad record window's Settings tab.</summary>
public sealed class LwSettings
{
    [Setting("Added talk amount (%)", Hint = "How much of our added talk you hear from people around you: gossip, reactions and banter. Victory and mourning lines, bar talk and criers always play unless this is 0. 100 is as written, 0 is none (vanilla talk is untouched). Conversations you start are not affected.",
        Min = 0, Max = 100, Step = 10)]
    public int Talk { get; set; } = 25;

    [Setting("Rumour and gossip amount (%)", Hint = "How often people pass on rumours, outlaw news, war talk and talk about titles. 100 is as written, 0 is none.",
        Min = 0, Max = 200, Step = 10)]
    public int Gossip { get; set; } = 25;
    [Setting("Rumours fit their speaker", Hint = "Travellers speak of the roads. Guards and traders pass on town news. Only rumours the squad hears use a speaker's allowance.")]
    public bool RumoursFitSpeaker { get; set; } = true;

    [Setting("Bar patrons chat", Hint = "Bar patrons talk among themselves when you are in the bar (Meitou does not do this by itself yet).")]
    public bool BarTalk { get; set; } = true;

    [Setting("Bar chat pause (seconds)", Hint = "How long a bar stays quiet after someone says something.", Min = 5, Max = 120)]
    public int BarTalkPause { get; set; } = 25;

    [Setting("Your own bar (test)", Hint = "Building Variety's Swamp Bar and Swamp Inn, when your squad builds one: squadmates inside talk over a drink, and visiting traders stop in for an hour if the bar and the town are open to the public and there's a free seat. Visitors need Meitou 0.23 or later.")]
    public bool OwnBar { get; set; } = PlayTest.On;

    [Setting("Visitors notice your buildings (test)", Hint = "Visitors to your outpost sometimes say something about a Building Variety building in their own people's style, or one their people can't stand.")]
    public bool BuildingStyleRemarks { get; set; } = PlayTest.On;

    [Setting("Squad speaks after a won fight", Hint = "Allow TWR's victory lines from your squad, including after a melee victory the game detects.")]
    public bool VictoryLines { get; set; } = true;

    [Setting("Enemies gloat when you lose", Hint = "Allow TWR's gloating lines from the winners when your squad goes down. The game's own melee-defeat reactions still apply.")]
    public bool EnemyVictoryLines { get; set; } = true;

    [Setting("Lookouts call out hostiles", Hint = "When hostile people come within about 150 m, the nearest of your squad calls them out by name (\"Dust Bandits on the ridge!\") and a squadmate may answer. Once per enemy squad every few hours, never mid-fight.")]
    public bool LookoutCalls { get; set; } = true;

    [Setting("Story alert sounds", Hint = "Play a short vanilla notification when a lookout calls out or a rival confronts your squad nearby.")]
    public bool StoryAlertSounds { get; set; }

    [Setting("Word on the road alerts", Hint = "Show screen messages when word reaches your squad about news, bounty hunters, outlaws, raiders and rivals. Off: it all still happens and goes into History or the Atlas, without the message on screen.")]
    public bool RoadAlerts { get; set; } = true;

    [Setting("Rival alerts", Hint = "Show screen messages when someone becomes a rival, gets away, beats your squad, ends up in chains or settles a grudge. Off: rivals still work the same and go into History and the Atlas, without the message on screen.")]
    public bool RivalAlerts { get; set; } = true;

    [Setting("Town criers", Hint = "Now and then, in a town that is not hostile to you, a local calls out fresh news from the roads that their faction would care about (wars and marches, outlaws raiding, raids beaten off, big deaths), or now and then their faction's proclamation. About every six minutes per town; each piece of news once a day.")]
    public bool TownCriers { get; set; } = true;

    [Setting("Squad mourns its fallen", Hint = "Your squad mourns its fallen by name, remembers where they fell, mutters at the faction that killed them, and remembers its scars.")]
    public bool Memorials { get; set; } = true;

    [Setting("Build graves", Hint = "Lets you place a Stone Grave, Cairn or Memorial (build menu, Camping). Off: new ones can't be placed; graves already built stay.")]
    public bool BuildGraves { get; set; } = PlayTest.On;

    [Setting("Remember the fallen at graves", Hint = "A squadmate who served with the fallen may say a few words when standing near their cairn or Memorial.")]
    public bool GraveRemembrance { get; set; } = PlayTest.On;

    [Setting("Town talk about Memorials", Hint = "People in the nearest town may speak of a named Memorial. The squad can hear the story and find it in the Atlas.")]
    public bool MemorialTownTalk { get; set; } = PlayTest.On;

    [Setting("Factions react to your titles", Hint = "Factions admire, fear or despise your squad's titles: lines, a one-time change in relations, refused jobs, a barman's gift.")]
    public bool TitleReactions { get; set; } = true;

    [Setting("Quests and outlaw contracts", Hint = "Townsfolk offer our quests and contracts on outlaws. Off: no new offers (jobs already taken can still be handed in).")]
    public bool Jobs { get; set; } = true;

    [Setting("Open job limit", Hint = "How many unpaid quests and contracts you can carry before nobody offers you more.", Min = 1, Max = 20)]
    public int JobCap { get; set; } = 5;

    [Setting("Job limit messages", Hint = "Say so in game when you reach the limit and when a slot frees up.")]
    public bool CapMessages { get; set; } = true;

    [Setting("Contract reach (km)", Hint = "How far from an outlaw's ground bounty givers offer contracts on them. 0 is anywhere.", Min = 0, Max = 30)]
    public int ContractReach { get; set; } = 12;

    [Setting("Outlaw news range (km)", Hint = "How far talk about a named outlaw travels from their ground (the whole map is about 30 km across). Townsfolk further away don't know them.", Min = 1, Max = 30)]
    public int NewsReach { get; set; } = 5;

    [Setting("Extra pay for distant outlaws", Hint = "Contracts on outlaws far from the giver pay more: nothing extra within 5 km, up to double at 25 km.")]
    public bool DistancePay { get; set; } = true;

    [Setting("Bounties grow while outlaws raid", Hint = "An outlaw who keeps raiding gets a bigger price on their head: a tenth more for each spell of raiding, up to double. Contracts pay the growth too.")]
    public bool GrowingBounties { get; set; } = true;

    [Setting("Contracts improve faction relations", Hint = "A faction you finish outlaw contracts for thinks a little better of you each time (+4 for a reported kill, +5 for a body handed in), up to friendly but never allied.")]
    public bool ContractFavours { get; set; } = true;

    [Setting("Alms and offerings", Hint = "Some townsfolk ask for alms (Empire towns), an offering to Okran (Holy Nation towns) or a donation to the Anti-Slavers' cause. Their faction thinks a little better of you, up to friendly, and what you give counts toward squad titles.")]
    public bool Alms { get; set; } = true;

    [Setting("Moving outlaw camps", Hint = "Named outlaws keep a camp in their regions that moves with the outlaw news: near towns when raiding, far away when lying low.")]
    public bool OutlawCamps { get; set; } = PlayTest.On;

    [Setting("Trampled ground at outlaw camps (test)", Hint = "On Meitou 0.27 and later: with moving outlaw camps on, the ground under a camp is bare dirt, and stays bare for three days after they leave. It's kept in your save, so turn this off and save before you remove the mod.")]
    public bool OutlawCampGround { get; set; } = PlayTest.On;

    [Setting("Find contract targets", Hint = "When you take a contract on a named outlaw, word says which town they were seen near. If they aren't out in the world, they're placed once in their own regions. Moving outlaw camps does this itself when it's on.")]
    public bool ContractTargets { get; set; } = true;
    [Setting("Mark job targets on the world map", Hint = "Someone you have an open job on is marked on the world map where they were last seen or reported.")]
    public bool JobMarks { get; set; } = true;

    [Setting("Outlaws send men after you", Hint = "An outlaw whose people your squad bloodied, and who lived, sends men after you two to four days later.")]
    public bool OutlawReprisals { get; set; } = true;

    [Setting("Town heat (towns remember crimes)", Hint = "Towns remember your crimes: guards warn, gates react, heat fades with time. Off: nobody reacts to heat.")]
    public bool Heat { get; set; } = true;

    [Setting("News from other mods", Hint = "Other mods can report what happens in the world (a town falls, a siege begins, a caravan is lost). Townsfolk near the place talk about it, and once your squad has heard it, it goes into History, the Atlas and Recap. With an economy mod such as Supply Lines, a local you ask also tells you when their own town is under siege, going hungry, or short of food or goods.")]
    public bool OtherModsNews { get; set; } = true;

    [Setting("Cage Beast talk", Hint = "With Cage Beast - Roaming Fortress: slavers, Guild crews, caged prisoners and noble hunters on its beasts say a word when your squad comes close, and townsfolk notice your own cage beast.")]
    public bool CageBeastTalk { get; set; } = true;

    [Setting("Animal companions remembered", Hint = "Squad animals have their own memorials and can earn a title by coming through fights.")]
    public bool AnimalCompanions { get; set; } = PlayTest.On;

    [Setting("Witnesses remember faces", Hint = "Someone who saw a crime may recognise the same culprit on their return to town.")]
    public bool WitnessesRememberFaces { get; set; } = true;          // on by default from build cm (the user's choice, 2026-12-06)

    [Setting("Squadmates remember each other", Hint = "In quiet moments a squadmate may speak about a friend they lost or avenged.")]
    public bool SquadMemories { get; set; } = PlayTest.On;

    [Setting("Squad nicknames", Hint = "At ease, squadmates who've served together a while call each other by names they've earned. A couple a day at most.")]
    public bool SquadNicknames { get; set; } = true;

    [Setting("Anniversaries", Hint = "The squad remembers its first milestones and the friends it lost when another year comes round.")]
    public bool Anniversaries { get; set; } = true;

    [Setting("Fallen leaders remembered (test)", Hint = "Verified captures and kills spread as local news and are remembered in History and the Atlas.")]
    public bool FallenLeaderStories { get; set; } = PlayTest.On;

    [Setting("Outpost history", Hint = "Record a finished outpost, its first defence and what a visitor learns about the fight.")]
    public bool RememberOutposts { get; set; } = true;

    [Setting("Outpost defence record (test)", Hint = "Record the raids your squad fought at its outposts and remember the people who fell there.")]
    public bool OutpostDefenceRecord { get; set; } = PlayTest.On;

    [Setting("Outpost couriers (test)", Hint = "A trader may carry a recent report to one of your public outposts. Needs Outpost history and News from other mods.")]
    public bool OutpostCouriers { get; set; } = PlayTest.On;

    [Setting("Outlaws behind caravan raids (test)", Hint = "With PZA's Supply Lines: when a caravan is raided on a road where a named outlaw is raiding, the news says whose lot it was and that outlaw's bounty grows.")]
    public bool CaravanCulprits { get; set; } = PlayTest.On;
    [Setting("Town handover history (test)", Hint = "Record changes of town ownership the squad witnesses or learns about. Observing changes requires a client with the town switch hook.")]
    public bool TownHandovers { get; set; } = PlayTest.On;
    [Setting("Marks on the world map (test)", Hint = "Meitou v0.20.2-nightly.20261117 and later: the world map marks rivals still about, outlaw camps the Atlas knows and places of news your squad heard this week.")]
    public bool MapMarks { get; set; } = PlayTest.On;
    [Setting("Heat on the world map (test)", Hint = "On Meitou 0.24.4 and later, tint towns with heat and known outlaw camps. Amber is noticed, orange is wanted, and red is hunted.")]
    public bool MapHeat { get; set; } = PlayTest.On;   // on in play test builds (play test cr, 2026-12-09)
    [Setting("Last known whereabouts (test)", Hint = "Keep the last place a rival or camp was seen or reported. Seen locations and rumours can go stale.")]
    public bool LastKnownPlaces { get; set; } = PlayTest.On;
    [Setting("Squadmate chronicle chapters", Hint = "The saved chronicle gives each squadmate a chapter and shows titles within reach.")]
    public bool ChronicleChapters { get; set; } = true;
    [Setting("Heard lately (test)", Hint = "Show up to 20 recent TWR conversation openings in the Squad Record on supported Meitou versions.")]
    public bool HeardLately { get; set; } = PlayTest.On;
    [Setting("Mark TWR's lines (test)", Hint = "Put a small TWR mark on the mod's dialogue and bubbles on supported Meitou versions.")]
    public bool MarkTwrLines { get; set; } = PlayTest.On;
    [Setting("Keep squad memories on import", Hint = "Keep the squad's record, History and keepsakes when importing a save. The imported towns and factions start with fresh memories.")]
    public bool KeepImportMemory { get; set; } = true;
    [Setting("Ask townsfolk for news", Hint = "Meitou 0.20.2 and later: right-click someone in a town and ask for news. They tell you the biggest news that has reached them, and your squad has heard it.")]
    public bool AskForNews { get; set; } = true;
    [Setting("Factions' change of heart in History", Hint = "Meitou v0.20.2-nightly.20261117 and later: when a faction turns against your squad or warms to it, History says why (a killing, a crime they saw, a war).")]
    public bool RelationNews { get; set; } = true;
    [Setting("Towns miss stolen goods", Hint = "Meitou 0.21 and later: goods your people take from a town's shops, homes and machines raise that town's heat. Seen, at once (on top of the crime itself); unseen, when the town misses them half a day later, and only if it already knows your squad for trouble. Picking over the dead in or near a town counts a little, if one of the locals sees it. Worth more, more heat; valuable goods go into History.")]
    public bool TheftHeat { get; set; } = true;

    [Setting("Prices by reputation (test)", Hint = "Town traders remember your squad's favours, trouble and titles, on clients that expose the trade price hook.")]
    public bool ReputationPrices { get; set; } = PlayTest.On;
    [Setting("Rivals", Hint = "Someone your squad beats and leaves alive can come back for it: renamed for what happened, stronger each time, talked about in town and listed in the Atlas.")]
    public bool Rivals { get; set; } = true;
    [Setting("Rivals' names over their heads", Hint = "Show a rival's name above them, once you've heard of them. Needs Meitou 0.34 or later, and Show names on in the game's options.")]
    public bool RivalNameTags { get; set; } = true;
    [Setting("Recruit beaten rivals", Hint = "A rival you defeat three times may ask to join your squad. A rival who killed a squadmate stays an enemy.")]
    public bool RecruitRivals { get; set; } = true;
    [Setting("Grudge title (test)", Hint = "Earn a squad title by killing three different known rivals in the field.")]
    public bool RivalMilestones { get; set; } = PlayTest.On;
    [Setting("Outlaw successors", Hint = "A few days after a named outlaw dies or is jailed, one of their gang takes over the same ground under a new name, with a smaller bounty and a new contract. If the outlaw gets out and stays out, the successor steps down.")]
    public bool OutlawSuccessors { get; set; } = true;
    [Setting("Towns hire bounty hunters", Hint = "A town that has you marked as hunted hires a crew of blades to track your squad down.")]
    public bool BountyHunters { get; set; } = true;
    [Setting("Hunters rob a beaten squad", Hint = "When a bounty crew or an outlaw's men beat your squad, they take half your cats (5,000 at most) and walk off. Beat them before they get away and you get it back. Off: they take nothing, and stay after you unless they bandage somebody.")]
    public bool HuntersRob { get; set; } = true;            // on for everyone, and apart from the bandaging (the user, 2026-12-28)
    [Setting("Bounty crews bandage a beaten squad", Hint = "A bounty crew that leaves nobody in your squad on their feet bandages one of you before it goes, so that one can help the others. Needs a first aid kit among them. Works with robbing on or off.")]
    public bool CrewsBandage { get; set; } = true;
    [Setting("Bounty crews wait outside towns", Hint = "Crews wait outside any town your squad is in and pick up the hunt when you leave, so a town's guards are not drawn into the fight.")]
    public bool BountyCrewsWaitOutside { get; set; } = true;

    [Setting("Small factions raid big ones (test)", Hint = "Small factions now and then send a raiding party to lurk near a big enemy's town for two days: Flotsam against the Holy Nation, Anti-Slavers against slavers, rebel farmers against the Cities, Cannibal Hunters against cannibals. Talk follows what happened.")]
    public bool HarassmentRaids { get; set; } = PlayTest.On;

    [Setting("Trophies and keepsakes", Hint = "Named outlaws carry a token you can take, a fallen squadmate leaves a keepsake to the one who mourns them, and admiring barmen add their faction's charm to a gift. On Meitou 0.18 and later they are worn in a neck slot.")]
    public bool Trophies { get; set; } = true;
    [Setting("Individual keepsake stories (test)", Hint = "New keepsakes remember who they belonged to. Turn one over to read its story.")]
    public bool KeepsakeProvenance { get; set; } = PlayTest.On;

    [Setting("Prisoner cases", Hint = "Remember notable captives confirmed in your cages. Word of their capture can reach nearby towns.")]
    public bool PrisonerCases { get; set; } = true;
    [Setting("Prisoner deals", Hint = "Choose a lawful delivery for a wanted captive or settle a ransom with a visiting envoy.")]
    public bool PrisonerDeals { get; set; } = true;
    [Setting("Western Hive envoys", Hint = "A Western Hive caravan can come to a public outpost to ask about its Queen.")]
    public bool HiveEnvoys { get; set; } = true;
    [Setting("Outlaw recovery parties", Hint = "Keep a Dust Bandit leader in your cage for a day and their gang may send people to break them out.")]
    public bool PrisonerRecovery { get; set; } = true;
    [Setting("Shek gate recovery", Hint = "Kral's Chosen may attack your gate to free Maruka Tal-Khesh. Needs outlaw recovery parties.")]
    public bool ShekGateRecovery { get; set; } = true;
    [Setting("Covert prisoner recovery", Hint = "Sand Ninjas may sneak in and pick your locks to free Sayo of the Grey Ribbon. Needs outlaw recovery parties.")]
    public bool CovertRecovery { get; set; } = true;
    [Setting("Escorts for freed prisoners", Hint = "Envoys and recovery parties can walk a freed captive home.")]
    public bool PrisonerEscorts { get; set; } = true;

    [Setting("Guest beds (test)", Hint = "Offer an ordinary bed in a public outpost to visiting traders for 100 cats. Select the bed to offer it or take it off offer.")]
    public bool GuestBeds { get; set; } = PlayTest.On;

    [Setting("Visible neck charms (test)", Hint = "Show the Shek and Holy Nation charms when worn in the neck slot on supported Meitou builds.")]
    public bool VisibleNeckCharms { get; set; } = PlayTest.On;

    [Setting("Neck slot position: left (restart)", Hint = "Where the neck slot sits in the character window: pixels from its left edge. Takes effect after restarting the game. Not used when Extra Inventory Sections is on: charms go in its neck slot.", Min = 0, Max = 800, Step = 2)]
    public int NeckSlotX { get; set; } = 366;    // centred under the info box (play test 2026-12-05: its NECK label sat on the box edge at 336,224)

    [Setting("Neck slot position: top (restart)", Hint = "Where the neck slot sits in the character window: pixels from its top edge. Takes effect after restarting the game. Not used when Extra Inventory Sections is on: charms go in its neck slot.", Min = 0, Max = 800, Step = 2)]
    public int NeckSlotY { get; set; } = 236;

    [Setting("Kindness remembered", Hint = "Remember people the squad helps in a life-threatening moment. Needs Meitou 0.23 or later.")]
    public bool KindnessRemembered { get; set; } = true;

    [Setting("Days between kindness reunions", Hint = "Give an old kindness time to be remembered before another person speaks.", Min = 1, Max = 14, Step = 1)]
    public int KindnessReunionDays { get; set; } = 3;

    [Setting("Squad record in the game's panels", Hint = "Meitou 0.23 and later: each squad member's titles and record in the character panel, how a keepsake's owner fell when you hover over it, and which town signed a bounty hunter's warrant.")]
    public bool RecordInPanels { get; set; } = true;

    [Setting("Atlas tab", Hint = "The Atlas tab: places you know and the people talked about, filled by the gossip your squad overhears.")]
    public bool Atlas { get; set; } = true;

    [Setting("Live Atlas portraits", Hint = "Show the current face and clothing of known people nearby, when Meitou can draw them.")]
    public bool LiveAtlasPortraits { get; set; } = true;

    [Setting("Saved character tags (test)", Hint = "Keep a saved marker for characters The Wasteland Remembers has verified. Needs a Meitou with character tags.")]
    public bool SavedCharacterTags { get; set; } = PlayTest.On;

    [Setting("Panel icons (test)", Hint = "Mark earned titles and active features with a small icon on newer Meitou builds.")]
    public bool PanelIcons { get; set; } = PlayTest.On;

    [Setting("Titles in character names (test, restart)", Hint = "Show a squadmate's latest earned title beside their name in their own panels. Restart Meitou after turning this on.")]
    public bool TitlesInCharacterNames { get; set; } = PlayTest.On;

    [Setting("Lighter checks", Hint = "Refresh existing Atlas detail pages and the Squad Record panels half as often. The squad still records events and hears news at the usual rate.")]
    public bool LighterChecks { get; set; }

    [Setting("Squad record button position", Hint = "Where the Squad record button at the top of the screen sits. The first place shows it only while the TWR button isn't on the HUD, any other place always shows it. Hidden: no top button (the TWR button, the hotkey and the map screen's button still open the window).",
        Options = ["Top, beside Feedback", "Top right, lower", "Top right", "Top left, lower", "Top left", "Hidden"])]
    public string RecordButton { get => StatsUi.Position; set => StatsUi.Position = value; }

    [Setting("TWR button above the build button", Hint = "A square TWR button just above the build (hammer) button that opens and closes the Squad record window.")]
    public bool HudButton { get => StatsUi.ShowHudButton; set => StatsUi.ShowHudButton = value; }

    [Setting("Squad record window look", Hint = "Vanilla: the window and the TWR button in the game's own rusted plates, buttons and paper boxes. Plain: flat colours (try it if a UI mod's skins make the window hard to read). Framed: a shadowed frame, a parchment title band and warm brown tabs.",
        Options = ["Vanilla", "Plain", "Framed"])]
    public string RecordLook { get => StatsUi.Look; set => StatsUi.Look = value; }

    [Setting("Squad record hotkey", Hint = "The key that opens and closes the Squad record window. None of these is bound by Kenshi; Off for no key.",
        Options = ["U", "N", "O", "Off"])]
    public string RecordHotkey { get => LivingWasteland.MeitouMod.RecordHotkey.Key; set => LivingWasteland.MeitouMod.RecordHotkey.Key = value; }

    [Setting("Native record hotkey (restart)", Hint = "Use Settings > Controls to bind the record on supported Meitou builds. The current record hotkey choice supplies the initial default.")]
    public bool NativeRecordHotkey { get; set; } = true;

    [Setting("Notices", Hint = "Small messages that float up for a few seconds: a squad member gaining a skill level, and a faction's standing with you going up (green) or down (red).",
        Options = ["Skills and standing", "Skills only", "Standing only", "Off"])]
    public string Notices { get => LivingWasteland.MeitouMod.Notices.Mode; set => LivingWasteland.MeitouMod.Notices.Mode = value; }

    [Setting("Notices position", Hint = "Where the floating notices appear on screen.", Options = ["Top centre", "Left side", "Right side"])]
    public string NoticesPlace { get => LivingWasteland.MeitouMod.Notices.Place; set => LivingWasteland.MeitouMod.Notices.Place = value; }

    [Setting("Send moments to the Recap mod", Hint = "If the Recap mod is installed, titles, last stands, towns marking you as wanted or hunted, bounty hunters, outlaw reprisals and grown bounties appear in its recap.")]
    public bool RecapMoments { get; set; } = true;

    [Setting("Log quest changes (for testing)", Hint = "Write every quest step change to log.txt (useful for play tests).")]
    public bool LogChanges { get; set; } = true;

    [Setting("Entrusted cargo (test)", Hint = "Allow valuable delivery jobs with a repayment option. Existing obligations can always be settled.")]
    public bool EntrustedCargo { get; set; }

    volatile bool playtestDiagnostics = PlayTest.On;
    [Setting("Collect playtest diagnostics", Hint = "Keep a timeline across saves and loads. In Squad record > History, mark a test point or export the playtest log.")]
    public bool PlaytestDiagnostics { get => playtestDiagnostics; set => playtestDiagnostics = value; }
}

public sealed class LwMod : IMod
{
    /// <summary>Our id in meitou.json. Harmony ids start with it, so anything that asks who patches a game function (Watchdog) finds us.</summary>
    internal const string ModId = "LivingWastelandMeitou";

    internal static LwSettings Settings = new();
    internal static Action<string> Log = _ => { };
    internal static string JobVariable = "LW open jobs";
    /// <summary>The build this helper was made for (modgen/BUILD_ID); the data mods carry theirs in lw_codes.json.</summary>
    public static string DataBuild = "unknown";
    public const string HelperBuild = "20261230dn";
    internal static List<RumourCode> Rumours = [];
    internal static List<(int Index, string Name)> Outlaws = [];

    public void Initialize(ModContext c)
    {
        ActiveFeatures.Clear();
        string path = Path.Combine(c.Folder, "lw_codes.json");
        if (!File.Exists(path))
        {
            c.LogError($"{path} is missing: build the data mods with --target meitou and copy lw_codes.json next to the DLL");
            return;
        }
        var table = JsonSerializer.Deserialize<CodeTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("lw_codes.json is empty");
        WorldKinds.SilentInTheBaseGame = (table.Silent ?? []).ToHashSet(StringComparer.Ordinal);
        LwState.Initial = table.Variables.ToDictionary(v => v.Name, v => v.Initial);
        PlaytestLog.EngineLog = c.Log;
        Log = line => { PlaytestLog.Message(line); LogTally.Count(line); c.Log(line); };
        RecordHost.Log = Log;
        SquadRoles.Context = c;
        JobsPage.Context = c;
        JobsPage.Details = table.JobDetails ?? [];
        BountyReceipts.Camps = table.Camps ?? [];
        BountyReceipts.Register(new HarmonyLib.Harmony($"{LwMod.ModId}.bountyreceipts"));
        JobsPage.CargoJobs = JobsPage.Details.Where(job => job.Value.Cargo is not null).Select(job => job.Key).Order(StringComparer.Ordinal).ToArray();
        EntrustedCargo.Register(c);
        RecordHost.LogChanges = () => Settings.LogChanges;
        RecapLink.Enabled = () => Settings.RecapMoments;
        RecapLink.Source = "LivingWasteland";
        Settings.JobCap = table.Jobs?.Cap ?? 5;
        UiLanguage.Register(c);
        DialogueLanguage.Register(c, Log);
        PanelLines.LoadArt(c.Folder);
        MoonscriptLink.Register(c);
        var settings = c.AddSettings(Settings);
        SettingsFile.Attach(settings, "LivingWastelandMeitou");
        CharacterTitleDisplay.WatchSettings(settings);
        settings.Changed += setting =>
        {
            if (PlaytestLog.Enabled || setting.Key == nameof(LwSettings.PlaytestDiagnostics))
                PlaytestLog.Control(setting.Key, "setting changed", setting.Text);
        };
        if (table.Jobs is { } jobs) JobVariable = jobs.Variable;

        RegisterVariables(c, table.Variables, table.VariableMoments);
        RegisterQuestRoutes(c, table.QuestRoutes);
        RegisterTakes(c, table.TakeItems);
        RegisterSquadItems(c, table.SquadItems);
        foreach (var deed in table.Deeds ?? [])
            c.AddDialogueEffect(deed.Code, act => DeedOpinion(act.World, act.Speaker, deed.Item, act.Effect.Value));
        HeldTruth.Targets = (table.HeldTargets ?? []).Select(held => held.Item).ToArray();
        foreach (var held in table.HeldTargets ?? [])
            c.AddDialogueCondition(held.Code, check => check.Compare(HeldTruth.Delivered(check.World, held.Item) ? 1 : 0));
        Been.Regions = (table.Been ?? []).SelectMany(b => b.Regions).ToHashSet(StringComparer.Ordinal);
        foreach (var been in table.Been ?? [])
            c.AddDialogueCondition(been.Code, check => check.Compare(Been.DaysSince(LwState.For(check.World).Core, been.Regions, check.World.GameHours)));
        foreach (var person in table.AboutPeople ?? [])
            c.AddDialogueCondition(person.Code, check => check.Matches(StillAbout(check.World, person.Item)));
        RegisterCarried(c, table.Carried);
        Rumours = table.Rumours ?? [];
        foreach (var r in Rumours)
        {
            string state = r.State;
            c.AddDialogueCondition(r.Code, check => check.Compare(LwState.For(check.World).Core.DaysSince(state, check.World.GameHours)));
        }
        if (table.Jobs is { CapCondition: > 0 } j)
            c.AddDialogueCondition(j.CapCondition, check => check.Matches(LwState.For(check.World).Get(JobVariable) < Settings.JobCap));
        if (table.ContractOffers is { } contracts)
        {
            c.AddDialogueCondition(contracts.Offer, check =>
            {
                bool ok = ContractOffers.Allows(check.World, check.Subject, check.Condition.Value);
                if (!ok) OfferWhy(check.World, check.Speaker, check.Subject, $"band {check.Condition.Value}", $"the squad isn't ready for band {check.Condition.Value} work (or is carrying someone)", squadWide: true);
                return check.Matches(ok);
            });
            c.AddDialogueCondition(contracts.Handin, check =>
            {
                int index = check.Condition.Value - 1;
                return check.Matches(index >= 0 && index < contracts.Targets.Count &&
                    ContractOffers.CarryingTarget(check.World, check.Subject, contracts.Targets[index]));
            });
        }

        RegisterNotoriety(c, table.Notoriety);
        RegisterNews(c, table.Outlaws ?? [], table.Wars ?? []);
        RegisterWarTowns(c, table.WarTowns);
        RegisterNamedKills(c, table.NamedKills ?? []);
        foreach (var held in table.NamedHeld ?? [])
            c.AddDialogueCondition(held.Code, check => check.Matches(HeldTruth.HeldNamed(check.World, LwState.For(check.World).Data, held.Item)));
        RegisterCamps(c, table.Camps ?? [], table.CampNews);
        RegisterTemperaments(c, table.Temperaments, table.Business is { SpeakerCode: > 0 } trades
            ? new BusinessSpeakers(trades.Speakers, trades.LeaderSquads, trades.MemberSquads) : null);
        RegisterMemorials(c, table.Memorials);
        if (table.AtRebirth > 0)
            c.AddDialogueCondition(table.AtRebirth, check => check.Matches(AtRebirth(check.World, check.Speaker)));
        if (table.LivedIn > 0)
            c.AddDialogueCondition(table.LivedIn, check => check.Matches(LivedIn(check.World, check.Speaker)));
        if (table.OfTheKingdom > 0)
            c.AddDialogueCondition(table.OfTheKingdom, check => check.Matches(OfTheKingdom(check.World, check.Speaker)));
        if (table.JobGivers is { Code: > 0, Jobs: { } personal } givers)
        {
            JobGivers.Asked = personal;
            c.AddDialogueCondition(givers.Code, check => JobGivers.Answers(check.World, check.Speaker, personal, check.Condition.Value));
        }
        if (table.Pacifier > 0)
            c.AddDialogueCondition(table.Pacifier, check =>
            {
                var characters = check.World.Characters;
                bool pacifier = characters.TryResolveNext(check.Speaker, out int slot) &&
                    characters.Cold(slot)?.RecordId is "58277-Dialogue.mod" or "58278-Dialogue.mod" or "58279-Dialogue.mod"
                        or "58280-Dialogue.mod" or "58287-Dialogue.mod" or "65061-Dialogue.mod";
                return check.Matches(pacifier);
            });
        if (table.Night > 0)
            c.AddDialogueCondition(table.Night, check => check.Matches(WorldKinds.IsNight(check.World.GameHours)));
        if (table.Tip > 0)
        {
            c.AddDialogueCondition(table.Tip, check => check.Matches(TipTurns.Due(check.World, check.Subject)));
            c.AddDialogueEffect(table.Tip, act => TipTurns.Told(act.World, act.Target));
        }
        if (table.Unheld > 0)
            c.AddDialogueCondition(table.Unheld, check => check.Matches(!Held(check.World, check.Subject)));
        if (table.Animal > 0)
            c.AddDialogueCondition(table.Animal, check => check.Matches(IsAnimal(check.World, check.Subject)));
        if (table.Outnumbered > 0)
            c.AddDialogueCondition(table.Outnumbered, check => check.Matches(Outnumbered(check.World, check.Speaker, check.Subject)));
        if (table.CarryingStranger > 0)
            c.AddDialogueCondition(table.CarryingStranger, check => check.Matches(CarryingStranger(check.World, check.Subject)));
        if (table.Business is { Code: > 0 } business)
        {
            var unlockable = new HashSet<string>(business.Roots ?? [], StringComparer.Ordinal);
            c.AddDialogueCondition(business.Code, check => check.Compare(UnlockedBusiness(check.World, check.Speaker, unlockable)));
            var speakers = new BusinessSpeakers(business.Speakers, business.LeaderSquads, business.MemberSquads);
            if (business.SpeakerCode > 0)
                c.AddDialogueCondition(business.SpeakerCode, check => check.Compare(DoesBusiness(check.World, check.Speaker, speakers) ? 1 : 0));
        }
        if (table.Gear is { } gear)
        {
            if (gear.Weapon > 0) c.AddDialogueCondition(gear.Weapon, check => check.Compare(GearLevelOn(check.World, check.Subject, armour: false)));
            if (gear.Armour > 0) c.AddDialogueCondition(gear.Armour, check => check.Compare(GearLevelOn(check.World, check.Subject, armour: true)));
        }
        if (table.Said is { Code: > 0 } said)
            c.AddDialogueEffect(said.Code, act =>
            {
                Log(LogTally.SaidLine(said.Roots ?? [], act.Effect.Value,
                    SaidName(act.World, act.Speaker), SaidName(act.World, act.Target)));
                HeardLately.Record(act);
            });
        foreach (var np in table.NearPlaces ?? [])
        {
            string town = np.Town;
            c.AddDialogueCondition(np.Code, check => check.Matches(NearTown(check.World, check.Speaker, town)));
        }
        foreach (var fp in table.FarPlaces ?? [])
        {
            string town = fp.Town;
            c.AddDialogueCondition(fp.Code, check => check.Matches(TownRing(check.World, check.Speaker, town) == 1));
        }
        if (table.Favours is { } favours)
        {
            c.AddDialogueEffect(favours.Code, act => { if (Settings.ContractFavours) Favour(act.World, act.Speaker, act.Effect.Value, favours.Cap); });
            if (favours.AlmsQuote > 0)
                c.AddDialogueCondition(favours.AlmsQuote, check =>
                {
                    int offer = check.Condition.Value;
                    return check.Matches(Settings.Alms &&
                        (int)QuoteAlms(check.World, check.Speaker, offer / 10, favours.Cap) == offer % 10);
                });
            if (favours.Truce > 0)
                c.AddDialogueEffect(favours.Truce, act => Truces.Begin(act.World, act.Speaker, act.Target, act.Effect.Value, "beaten before"));
            if (favours.Alms > 0)
                c.AddDialogueEffect(favours.Alms, act => GiveAlms(act.World, act.Speaker, act.Effect.Value, favours.Cap));
        }
        if (table.Marches is { } marches)
            c.AddDialogueCondition(marches.Marching, check => check.Matches(Marches.IsMarching(check.World, LwState.For(check.World).Population, check.Subject)));
        if (table.Raids is { Count: > 0 } raids)
        {
            c.AddSystem("lw-raids", ctx => new RaidsSystem(raids, ctx.Find<PopulationSystem>(), ctx.Data), SystemAnchor.End);
            for (int i = 0; i < raids.Count; i++)
            {
                int k = i;
                c.AddDialogueCondition(raids[i].State, check => check.Compare(RaidsSystem.For(check.World)?.StateOf(check.World, k) ?? 0));
                c.AddDialogueCondition(raids[i].Town, check => check.Compare(RaidsSystem.For(check.World)?.TownOf(check.World, k) ?? 0));
            }
            c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: raids"), _ => !Settings.HarassmentRaids ? "raids are off (the Squad record window's Settings tab)"
                : RaidsSystem.Latest?.Shown.Text ?? "no world yet", hasField: false);
        }
        if (table.Atlas is { } atlas)
            c.AddSystem("lw-atlas", ctx => new AtlasSystem(atlas, ctx.Find<Meitou.Simulation.Dialogue.DialogueSystem>(), ctx.Data), SystemAnchor.End);
        if (table.Trophies is { Keepsake: { Length: > 0 } keepsake })
        {
            LivingWasteland.MeitouMod.Trophies.Keepsake = keepsake;
            LivingWasteland.MeitouMod.Trophies.AddSlot(c, Settings.NeckSlotX, Settings.NeckSlotY);
            TrophyLooks.Register(c);
        }
        LivingWasteland.MeitouMod.Trophies.Warrant = table.Trophies?.Warrant;
        if (table.Trophies?.Keepsakes is { Count: > 0 } keepsakes)
        {
            KeepsakeBook.Slots = keepsakes;
            c.AddSystem("lw-keepsakes", ctx => new KeepsakeBook(ctx.Data), SystemAnchor.End);
        }
        if (table.Trophies is { } trophies)
            ItemUses.Register(c, [.. trophies.Keepsakes ?? [], trophies.Warrant ?? ""]);
        if (table.Graves is { } graves)
        {
            Graves.Register(c, graves, Log);
            Graves.RegisterPlacementRule(c, Log);
            GraveBook.Register(c);
        }
        AidUseWatch.Register(c);
        if (KindnessWatch.Available) KindnessVoices.Load(c.Folder, c.Log);
        c.Log(KindnessWatch.Available ? "kindness remembered: recording verified deeds"
            : "kindness remembered: needs Meitou 0.23 or later");
        RelationWatch.Register(c);
        TradeReputation.Register(c);
        c.AddSystem("lw-thefts", _ => new TheftsSystem(), SystemAnchor.End);
        c.AddSystem("lw-voices", _ => new OwnVoiceSystem(), SystemAnchor.End);
        c.AddSystem("lw-children", _ => new ChildrenSystem(), SystemAnchor.End);
        Thefts.Register(c);
        WorldReady.Register(c);
        RoadParties.Register(c);
        if (table.Hunters is { Squad: { Length: > 0 } crew })
        {
            c.AddSystem("lw-hunters", ctx => new HuntersSystem(crew, ctx.Find<PopulationSystem>(), ctx.Data), SystemAnchor.End);
            c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: bounty hunters"), _ => !Settings.BountyHunters ? "bounty hunters are off (the Squad record window's Settings tab)"
                : HuntersSystem.Latest?.Shown.Text ?? "no world yet", hasField: false);
        }
        // rivals (Rivals.cs): survivors the squad left alive who come back for it; their names in the town talk through word swaps
        c.AddSystem("lw-rivals", ctx =>
        {
            return new RivalsSystem(ctx.Data) { Population = ctx.Find<PopulationSystem>() };
        }, SystemAnchor.End);
        RivalOffers.Register(c);
        RivalsSystem.RegisterRoadRule(c);   // a hunting rival skips the fights of the road off screen (Rivals.Road.cs; Meitou with the hook)
        c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: rivals"), _ => !Settings.Rivals ? "rivals are off (the Squad record window's Settings tab)"
            : RivalsSystem.Latest?.Shown.Text ?? "no world yet", hasField: false);
        // news from other mods (News.cs, WastelandApi.Report): towns near the place talk about it through word swaps
        c.AddSystem("lw-news", ctx => new NewsSystem(ctx.Data), SystemAnchor.End);
        // Cage Beast - Roaming Fortress (CageBeastTalk.cs): its caravans and herds speak up when the squad comes close
        c.AddSystem("lw-cage-beast", ctx => new CageBeastTalk(ctx.Data), SystemAnchor.End);
        TownSwitchWatch.Register(c);
        PrisonerCases.Register(c, table.Camps ?? []);
        GuestBeds.Register(c);
        DeathNotices.Register(c);
        StoryStatuses.Register(c);
        PlatoonFates.Register(c);
        LifecycleWatch.Register(c);
        OutpostMemories.Register(c);
        Couriers.Register(c);
        OwnBar.Register(c, table.OwnBar);
        BuildingStyles.Register(c);
        HiveEnvoys.Register(c);
        PrisonerRecovery.Register(c, table.Camps ?? []);
        PrisonerEscorts.Register(c);
        TestCaptive.Register(c, table.Camps ?? []);
        if (PlayTest.On) PlayTestShortcuts.Register(c, table.Camps ?? []);
        c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: news from other mods"), _ => NewsSystem.Latest?.Shown.Text ?? "no world yet", hasField: false);
        if (PlayTest.On)
            c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: test news (type a town)"), d =>
            {
                if (string.IsNullOrWhiteSpace(d.Field)) return "type a town's name, e.g. Stack; it is reported as besieged (as another mod would)";
                NewsSystem.TestReports.Enqueue(("siege-began", d.Field.Trim()));
                return $"reporting a siege at {d.Field.Trim()} (see the log and the news row)";
            }, hasField: true);
        if (table.News is { } nw)
        {
            NewsSystem.Tokens = nw.Tokens;
            for (int k = 0; k < nw.Codes.Count; k++)
            {
                int slot = k;
                c.AddDialogueCondition(nw.Codes[k], check => check.Compare(NewsSystem.For(check.World)?.SlotValue(check.World, slot, check.Speaker) ?? 0));
            }
        }
        if (table.Rivals is { } rv)
        {
            RivalsSystem.Tokens = rv.Tokens;
            for (int k = 0; k < rv.Codes.Count; k++)
            {
                int slot = k;
                c.AddDialogueCondition(rv.Codes[k], check => check.Compare(RivalsSystem.For(check.World)?.SlotValue(check.World, slot, check.Speaker) ?? 0));
            }
        }
        // and nobody runs through every rumour in town (seen in play, bv: one vagrant told them all): GossipMemory.MaxPerDay each
        GossipLink.DeliveryAvailable = table.Gossip is { Delivery: > 0 };
        if (table.Gossip is { Code: > 0 } g)
        {
            c.AddDialogueCondition(g.Code, check => check.Matches(GossipAllowed(check, writtenChance: g.WrittenChance)));
            if (g.Road > 0) c.AddDialogueCondition(g.Road, check => check.Matches(GossipAllowed(check, RumourTopic.Road, writtenChance: g.WrittenChance)));
            if (g.Civic > 0) c.AddDialogueCondition(g.Civic, check => check.Matches(GossipAllowed(check, RumourTopic.Civic, writtenChance: g.WrittenChance)));
            if (g.Uncounted > 0) c.AddDialogueCondition(g.Uncounted, check => check.Matches(GossipAllowed(check, uncounted: true, writtenChance: g.WrittenChance)));
            if (g.Rival > 0) c.AddDialogueCondition(g.Rival, check => check.Matches(!GossipLink.Preview || GossipAllowed(check, RumourTopic.Road, writtenChance: true)));
            if (g.Delivery > 0) c.AddDialogueEffect(g.Delivery, GossipLink.Queue);
        }
        if (table.Talk is { Code: > 0 } t)
        {
            if (t.Victory > 0)
                c.AddDialogueCondition(t.Victory, check => check.Matches(VictoryTalkAllowed(check.World, check.Speaker, check.Subject)));
            c.AddDialogueCondition(t.Code, check => check.Matches(TalkAllowed(check)));
            if (t.Spoke > 0) c.AddDialogueEffect(t.Spoke, act => OwnVoiceSystem.Spoke(act.World, act.Speaker, act.Effect.Value));
            foreach (var (feature, code) in t.Features ?? [])
            {
                Func<bool> on = feature switch { "jobs" => () => Settings.Jobs, "titles" => () => Settings.TitleReactions, "memorials" => () => Settings.Memorials, "alms" => () => Settings.Alms, _ => () => true };
                c.AddDialogueCondition(code, check => check.Matches(on()));
            }
        }
        c.AddSystem("lw-state", ctx =>
        {
            var population = ctx.Find<PopulationSystem>();
            ReadEnglishNames(ctx.Data);
            JobsPage.StateTrue = population is null ? null : state => population.States.IsTrue(state);
            JobsPage.NamedKilled = name => LwDeeds.Latest?.Record.KilledNamed(name) == true;
            return new LwSystem(population, ctx.Find<DialogueSystem>(), ctx.Data);
        }, SystemAnchor.End);
        c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: quests"), _ => LwState.Latest?.Summary() ?? "no world yet", hasField: false);
        c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: give up job (number or name)"), d =>
        {
            if (string.IsNullOrWhiteSpace(d.Field)) return "type the job's number from the quests row, or part of its name";
            d.Enqueue(new GiveUpJob(d.Field) { Tick = d.Tick });
            return $"giving up '{d.Field.Trim()}'";
        }, hasField: true);
        string data = table.Build is { Length: > 0 } b ? b : "unknown";
        DataBuild = data;
        c.Log(data == HelperBuild ? $"build {HelperBuild} (data and helper match)"
            : $"WARNING: data build {data} but helper build {HelperBuild}: run install_meitou.bat from the newest build folder, then restart Meitou");
        c.Log($"engine AI calls: PlatoonJobs.For {AiCompat.JobsShape}, attack orders by {AiCompat.AttackOrder}");
        c.Log($"{table.Variables.Count} quest variables, {table.TakeItems.Count} take-item codes, {Rumours.Count} rumour subjects, job limit {Settings.JobCap}, bar talk {(Settings.BarTalk ? "on" : "off")}");
        RecruitablePrisoners.Give(c.Data, table.Camps ?? [], Log);
        ScriptLock.Register(c, table.ScriptLock, Log);        // last: should anything above fail, our talk stays shut
    }

    /// <summary>Outlaw news (what each living named outlaw is up to) and war news (which factions are on campaign): WorldNews.cs.</summary>
    static void RegisterNews(ModContext c, List<OutlawCode> outlaws, List<WarCode> wars)
    {
        Outlaws = outlaws.Select(o => (o.Index, o.Name)).ToList();
        foreach (var o in outlaws)
        {
            int index = o.Index;
            c.AddDialogueCondition(o.Code, check => check.Compare(OutlawCampsSystem.DoingIn(check.World, index)));
        }
        foreach (var w in wars)
        {
            var (faction, player) = (w.Faction, w.Player);
            c.AddDialogueCondition(w.Code, check =>
            {
                var state = LwState.For(check.World);
                return check.Matches(WarNews.AtWar(state.Population, state.Data, faction, player) || !player && WarNews.Besieging(check.World, faction));
            });
        }
        c.Log($"news: {outlaws.Count} outlaws, {wars.Count} war conditions");
    }

    /// <summary>
    /// A number in [0, 1) for one gossip check: from the tick and the speaker, never from the world's random source (a condition must only read,
    /// and the same tick and speaker always give the same answer).
    /// </summary>
    static double GossipRoll(DialogueCheck check, ulong salt = 0)
    {
        Span<char> speakerBuf = stackalloc char[32];
        long speakerHash = GossipLink.FormatCharacterId(check.Speaker, speakerBuf, out int len)
            ? SquadRecord.StableHash(speakerBuf[..len])
            : SquadRecord.StableHash(check.Speaker.ToString());
        ulong h = (ulong)check.World.Tick * 0x9E3779B97F4A7C15UL ^ (ulong)speakerHash ^ salt * 0xC2B2AE3D27D4EB4FUL;
        h = (h ^ (h >> 31)) * 0xBF58476D1CE4E5B9UL;
        h ^= h >> 29;
        return (h >> 11) / (double)(1UL << 53);
    }

    /// <summary>Whether a line of ours may be said at all (the condition every line of ours that nobody asked for carries).</summary>
    internal static bool TalkAllowed(DialogueCheck check) => !Speech.Barking(check.World, check.Speaker)
        // 2.204: our lines are written for grown-ups: no child says one or is spoken to. Before the pacer, as below
        && !Children.Is(check.World, check.Speaker) && !Children.Is(check.World, check.Subject)
        // 2.198: before the pacer, so somebody resting doesn't take the next speaker's turn
        && OwnVoiceSystem.Suits(check.World, check.Speaker, check.Condition.Value) && TalkPacer.Allow(check.World, check.Speaker)
        // 2.88: nobody at a card table of PZA's Minigames speaks or is spoken to (CardTable)
        && !CardTable.Busy(check.World, check.Speaker) && !CardTable.Busy(check.World, check.Subject)
        // 2.97: nor does a guest another mod is hosting (Bathhouse, House of Pancakes), nor are they spoken to; bar talk aside, when the
        // host asked for it (WastelandApi.HostGuests). The subject is the listener, or the speaker again on
        // lines that may have no listener (meitou_target.py, listener_known)
        && !BathhouseGuests.KeptQuiet(check.World, check.Speaker)
        && (check.Subject == check.Speaker || !BathhouseGuests.Visiting(check.World, check.Subject))
        // lines fired on purpose (victory, mourning, criers) play unless the amount is 0; the amount thins the rest (play test of
        // bg: at the default 40% a lone fighter's victory lines were mostly lost to the roll)
        && (Settings.Talk >= 100 || (TalkPacer.Exempting && Settings.Talk > 0) || GossipRoll(check, 0x5A17) < Settings.Talk / 100.0);

    static bool GossipAllowed(DialogueCheck check, RumourTopic topic = RumourTopic.Any, bool uncounted = false, bool writtenChance = false)
    {
        if (GossipRoll(check) >= Settings.Gossip / (writtenChance ? 100.0 : 200.0)) return false;
        if (GossipLink.Preview)
        {
            if (uncounted) return true;
            if (topic != RumourTopic.Any && GiverRules.SpeakerTopic(RecordNameOf(check.World, check.Speaker)) is var role
                && role != RumourTopic.Any && role != topic) return false;
        }
        return GossipLink.MayTell(check.World, check.Speaker, check.World.GameHours);
    }

    /// <summary>
    /// War town names for the war talk's word swaps: one condition per town; the line's value is 1 + the attacking faction's place in the
    /// table's faction list, and the condition holds while that faction marches on that town.
    /// </summary>
    static void RegisterWarTowns(ModContext c, WarTownTable? t)
    {
        if (t is null) return;
        var factions = t.Factions;
        foreach (var town in t.Towns)
        {
            string name = town.Town;
            c.AddDialogueCondition(town.Code, check =>
            {
                int f = check.Condition.Value - 1;
                var state = LwState.For(check.World);
                bool on = f >= 0 && f < factions.Count &&
                    (WarNews.AttackedBy(state.Population, state.Data, factions[f], name) || WarNews.Besieging(check.World, factions[f], name));
                return check.Matches(on);
            });
        }
        c.Log($"war towns: {t.Towns.Count} towns, {factions.Count} factions");
    }

    /// <summary>
    /// Faction temperaments (TITLES_BY_FACTION.md): which titles a faction admires or despises changes how its people treat the holder.
    /// "Once" memory per faction and title (relations bump, gift) lives in the saved quest variables as "@temper faction|key".
    /// </summary>
    static void RegisterTemperaments(ModContext c, TemperamentTable? t, BusinessSpeakers? trade)
    {
        if (t is null) return;
        TitleViews = t.Views ?? [];
        var despises = t.Despises ?? [];
        c.AddDialogueCondition(t.Once, check =>
        {
            string? f = FactionOf(check.World, check.Speaker);
            return check.Matches(f is not null && LwState.For(check.World).Get(TemperKey(f, check.Condition.Value)) == 0);
        });
        c.AddDialogueEffect(t.Mark, act =>
        {
            if (FactionOf(act.World, act.Speaker) is { } f) LwState.For(act.World).Core.Set(TemperKey(f, act.Effect.Value), 1);
        });
        c.AddDialogueCondition(t.Despised, check =>
        {
            string? f = FactionOf(check.World, check.Speaker);
            bool hated = f is not null && despises.TryGetValue(EnglishNames.Faction(f), out var ids) && LwDeeds.For(check.World) is { } d
                && ids.Any(id => d.Holds(check.World, check.Subject, id));
            return check.Matches(Settings.TitleReactions && hated);
        });
        if (t.Giver > 0)
        {
            var offers = (t.Offers ?? []).Select((id, i) => (id, i)).ToDictionary(o => o.id, o => o.i + 1, StringComparer.Ordinal);
            c.AddDialogueCondition(t.Giver, check => OfferGivers.Makes(check.World, check.Speaker, check.Condition.Value, offers, trade));
        }
        foreach (var g in t.Gifts ?? [])
        {
            string item = g.Item;
            c.AddDialogueEffect(g.Code, act => Give(act, item, Math.Max(1, act.Effect.Value)));
        }
        c.Log($"temperaments: {despises.Count} factions refuse work to titles they despise, {t.Gifts?.Count ?? 0} gift items");
    }

    /// <summary>Memorials (Deeds.cs, Notoriety.cs): the target is a dead squadmate; days since the last loss; the town of the last loss;
    /// the target's faction killed one of the squad within the last 60 game days.</summary>
    /// <summary>Metres between two characters (the game's units are tenths of a metre); far away when either can't be found, so a "closer
    /// than" condition fails rather than firing on a stale handle.</summary>
    internal static double MetresApart(World world, CharacterId a, CharacterId b)
    {
        var table = world.Characters;
        if (a == b || !table.TryResolveNext(a, out int i) || !table.TryResolveNext(b, out int j)) return 1e6;
        return System.Numerics.Vector3.Distance(table.Next[i].Position, table.Next[j].Position) / 10.0;
    }

    static void RegisterMemorials(ModContext c, MemorialTable? t)
    {
        if (t is null) return;
        c.AddDialogueCondition(t.Mourn, check =>
        {
            var table = check.World.Characters;
            bool fallen = table.TryResolveNext(check.Subject, out int s) &&
                table.Cold(s) is { IsPlayer: true, Medical.Dead: true } cold && !OtherModsPeople.Runs(check.World, cold);
            return check.Matches(fallen);
        });
        if (t.SquadNear > 0)
            c.AddDialogueCondition(t.SquadNear, check =>
            {
                // other squad members on their feet within 50 m of the speaker: victory lines to the squad need someone to hear them
                var table = check.World.Characters;
                if (!table.TryResolveNext(check.Speaker, out int me)) return check.Compare(0);
                var at = table.Next[me].Position;
                int n = 0;
                for (int i = 0; i < table.HighWater; i++)
                    if (i != me && table.Next[i].Alive && table.Cold(i) is { IsPlayer: true, Animal: null, Medical: { Incapacitated: false, Dead: false } } cold
                        && System.Numerics.Vector3.DistanceSquared(table.Next[i].Position, at) < 500f * 500f
                        && !OtherModsPeople.Runs(check.World, cold)) n++;
                return check.Compare(n);
            });
        // Living Voices voices these moments itself: TWR's squad lines for them ask for 0 and stand down (COMPATIBILITY.md)
        if (t.VoicesAfterBattle > 0)
            c.AddDialogueCondition(t.VoicesAfterBattle, check => check.Compare(LivingVoicesLink.VoicesTopic(check.World, "AfterBattle") ? 1 : 0));
        if (t.VoicesPatching > 0)
            c.AddDialogueCondition(t.VoicesPatching, check => check.Compare(LivingVoicesLink.VoicesTopic(check.World, "PatchingUp") ? 1 : 0));
        if (t.TargetNear > 0)
            c.AddDialogueCondition(t.TargetNear, check => check.Compare(MetresApart(check.World, check.Speaker, check.Subject)));
        c.AddDialogueCondition(t.LossDays, check => check.Compare(LwDeeds.For(check.World)?.Record.DaysSinceLoss(check.World.GameHours) ?? 1e6));
        c.AddDialogueCondition(t.LossTown, check =>
        {
            string? place = LwDeeds.For(check.World)?.Record.LastLossPlace;
            int i = place is null ? -1 : OutlawCampsSystem.NewsTowns.FindIndex(n => string.Equals(n, TownNames.English(place), StringComparison.OrdinalIgnoreCase));
            return check.Compare(i + 1);
        });
        c.AddDialogueCondition(t.Feud, check =>
        {
            string? f = FactionOf(check.World, check.Subject);
            bool feud = f is not null && LwDeeds.For(check.World)?.Record.Feuds.TryGetValue(f, out double h) == true && check.World.GameHours - h < 60 * 24;
            return check.Matches(feud);
        });
        if (t.Scar > 0)
            c.AddDialogueCondition(t.Scar, check =>
            {
                var table = check.World.Characters;
                if (LwDeeds.For(check.World) is not { } d || !table.TryResolveNext(check.Subject, out int s) || table.Cold(s) is not { IsPlayer: true } cold)
                    return check.Compare(0);
                string key = d.Record.PeekKey(LwDeeds.Identity(cold), cold.Name);
                return check.Compare(d.Record.ScarHere(key, d.TownAt(table.Next[s].Position).Town));
            });
        c.Log("memorials: mourning, remembrance, feud and scar codes registered");
    }

    static string TemperKey(string faction, int key) => $"@temper {faction}|{key}";

    internal enum AlmsQuote { Full, Partial, Capped, NoGain }

    static int AlmsGain(int cats) => Math.Clamp(cats / 100, 1, 4);

    internal static AlmsQuote QuoteAlms(World world, CharacterId speaker, int cats, int cap)
    {
        if (Standing(world, speaker) is not { } standing ||
            standing.Relation <= Meitou.Data.Gameplay.FactionRelations.HostileThreshold) return AlmsQuote.NoGain;
        if (standing.Relation >= cap) return AlmsQuote.Capped;
        return cap - standing.Relation < AlmsGain(cats) ? AlmsQuote.Partial : AlmsQuote.Full;
    }

    internal static void GiveAlms(World world, CharacterId speaker, int cats, int cap)
    {
        if (!Settings.Alms || cats <= 0) return;
        ApplyFavour(world, speaker, AlmsGain(cats), cap, donation: true);
        if (LwDeeds.For(world) is not { } deeds) return;
        string recipient = FactionOf(world, speaker) is { Length: > 0 } name ? $" to {FactionInSentence(name)}" : "";
        deeds.Record.Note($"The squad donated {cats} cats{recipient}.");
        foreach (var said in deeds.Record.SetCrewStat("alms", deeds.Record.CrewStat("alms") + cats)) world.PostShown(said);
    }

    static (int Faction, string Name, float Relation)? Standing(World world, CharacterId speaker)
    {
        var data = LwState.For(world).Data;
        var table = world.Characters;
        if (data is null || world.Player.Faction < 0 || world.Player.Faction >= data.Factions.Count ||
            !table.TryResolveNext(speaker, out int slot) || table.Cold(slot) is not { Faction: var f } ||
            f < 0 || f >= data.Factions.Count || f == world.Player.Faction || data.Factions[f].Name.Length == 0) return null;
        return (f, data.Factions[f].Name, data.Relations.Get(f, world.Player.Faction));
    }

    /// <summary>What a faction thinks of something the squad did, taken into account the first time one of them says so. The remarks on sight
    /// did it every time, for deeds that stay done for ever, so walking past people was enough to sink or raise the squad (SWEEP.md F27).</summary>
    internal static void DeedOpinion(World world, CharacterId speaker, string deed, int amount)
    {
        if (amount == 0 || Standing(world, speaker) is not { } standing) return;
        var state = LwState.For(world);
        string key = $"@opinion {state.Data!.Factions[standing.Faction].Id} {deed}";
        if (state.Core.Get(key) != 0) return;
        state.Core.Set(key, 1);
        var (before, after) = state.Data.Relations.Add(standing.Faction, world.Player.Faction, amount);
        if (Settings.LogChanges) Log($"opinion: {standing.Name} {before:0} -> {after:0} ({deed})");
    }

    internal static string FactionInSentence(string name) => name.StartsWith("The ", StringComparison.Ordinal) ? "the " + name[4..] : name;

    /// <summary>A name for the "said" log line: the squad's own name for a squadmate (<see cref="LwDeeds.Who"/>), else the character's.</summary>
    internal static string? SaidName(World world, CharacterId id)
    {
        if (!world.Characters.TryResolveNext(id, out int slot) || world.Characters.Cold(slot) is not { } cold) return null;
        return cold.IsPlayer && LwDeeds.For(world) is { } deeds ? deeds.Who(cold) : cold.Name;
    }

    internal static void Favour(World world, CharacterId speaker, int amount, int cap) =>
        ApplyFavour(world, speaker, amount, cap, donation: false);

    static void ApplyFavour(World world, CharacterId speaker, int amount, int cap, bool donation)
    {
        if (amount <= 0 || Standing(world, speaker) is not { } standing) return;
        var (f, name, now) = standing;
        if (now >= cap || now <= Meitou.Data.Gameplay.FactionRelations.HostileThreshold) return;
        var data = LwState.For(world).Data!;
        var (before, after) = data.Relations.Add(f, world.Player.Faction, Math.Min(amount, cap - now));
        string shown = FactionInSentence(name);
        world.PostShown(after >= cap ? $"{char.ToUpperInvariant(shown[0])}{shown[1..]} count you as friends now. Not the kind who'd bleed for you, but friends."
            : $"{char.ToUpperInvariant(shown[0])}{shown[1..]} think a little better of you.");
        if (!donation && after >= cap && LwDeeds.For(world) is { } deeds) deeds.Record.Note($"Enough jobs done for {shown}: they count the squad as friends.");
        if (Settings.LogChanges) Log($"favour: {name} {before:0} -> {after:0}");
    }

    /// <summary>The name of the character's record ("Starving Vagrant"), or null if it can't be read.</summary>
    /// <summary>The giver condition on every offer of work: not a vagrant, and not someone who sells (GiverRules).</summary>
    internal static bool MayOfferWork(World world, CharacterId who)
    {
        var data = LwState.For(world).Data;
        var table = world.Characters;
        var cold = table.TryResolveNext(who, out int s) ? table.Cold(s) : null;
        if (Children.Is(world, who, cold)) return false;
        var record = data is not null && cold?.RecordId is { } id ? data.Db.Find(id) : null;
        return GiverRules.MayOffer(record?.BaseName, record?.GetBool("is trader") ?? false);
    }

    internal static string? RecordNameOf(World world, CharacterId who)
    {
        var data = LwState.For(world).Data;
        var table = world.Characters;
        if (data is null || !table.TryResolveNext(who, out int s) || table.Cold(s) is not { RecordId: { } id }) return null;
        return data.Db.Find(id)?.BaseName;
    }

    /// <summary>Teaches <see cref="EnglishNames"/> what a translated game calls its factions, towns, races and people.</summary>
    internal static void ReadEnglishNames(PopulationData? data)
    {
        if (data?.Db is not { } db) return;
        IEnumerable<(string, string)> Of(Meitou.Data.Fcs.FcsRecordType type) => db.OfType(type).Select(r => (r.Name, r.BaseName));
        EnglishNames.LearnFactions(Of(Meitou.Data.Fcs.FcsRecordType.Faction));
        EnglishNames.LearnTowns(Of(Meitou.Data.Fcs.FcsRecordType.Town));
        EnglishNames.LearnRaces(Of(Meitou.Data.Fcs.FcsRecordType.Race));
        EnglishNames.LearnPeople(Of(Meitou.Data.Fcs.FcsRecordType.Character));
    }

    static string? FactionOf(World world, CharacterId who)
    {
        var data = LwState.For(world).Data;
        var table = world.Characters;
        if (data is null || !table.TryResolveNext(who, out int s) || table.Cold(s) is not { } cold) return null;
        return cold.Faction >= 0 && cold.Faction < data.Factions.Count ? data.Factions[cold.Faction].Name : null;
    }

    /// <summary>Gives `count` of an item to the effect's target (a barman's "on the house") and says so; what doesn't fit is dropped at their feet,
    /// as the game does with its own gifts.</summary>
    static void Give(DialogueAct act, string itemRecord, int count)
    {
        var data = LwState.For(act.World).Data;
        var table = act.World.Characters;
        if (data is null || !table.TryResolveNext(act.Target, out int slot) || table.Cold(slot)?.Inventory is not { } inventory) return;
        int given = 0, dropped = 0;
        for (; given < count; given++)
        {
            if (data.Items.Create(itemRecord) is not { } item) break;
            if (InventoryCompat.Add(inventory, item)) continue;
            act.World.GroundItems.Drop(item, table.Next[slot].Position, 0);
            dropped++;
        }
        string name = data.Db.Find(itemRecord)?.Name ?? itemRecord;
        if (given > 0) act.World.PostShown($"Received {name}{(given > 1 ? $" x{given}" : "")}{(dropped > 0 ? " (no room: it's on the ground)" : "")}");
        if (Settings.LogChanges) Log($"gift: {given} of {count} x {name}{(dropped > 0 ? $", {dropped} on the ground" : "")}");
    }

    /// <summary>How far a character stands from an outlaw's ground (float.MaxValue when unknown: then reach does not limit and no bonus is paid).</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Numerics.Vector3[]> townAt = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether a speaker is near a town (talk about a boss stays near the boss's home): within 1.6 times the "Outlaw news range" (8 km by
    /// default; the map is about 30 km across) of any town of that name (several cannibal villages share one). A town the world does not have
    /// (renamed or removed by another mod) does not hold talk back.
    /// </summary>
    static bool NearTown(World world, CharacterId who, string town) => TownRing(world, who, town) == 0;

    /// <summary>
    /// Which ring of a town's news a speaker is in (CampRules.NewsRing): 0 near (within 1.6 times the "Outlaw news range", 8 km by
    /// default), 1 far (out to twice that: the garbled versions, content/x_far_news.json), 2 beyond. A town the world does not have
    /// (renamed or removed by another mod), or a speaker who can't be found, counts as near: the plain news is said, the garbled is not.
    /// </summary>
    internal static int TownRing(World world, CharacterId who, string town)
    {
        var data = LwState.For(world).Data;
        if (data is null || !world.Characters.TryResolveNext(who, out int s)) return 0;
        var at = townAt.GetOrAdd(town, t =>
        {
            var list = new List<System.Numerics.Vector3>();
            for (int i = 0; i < data.Sites.Count; i++)
                if (TownHeatSite.Named(data.Sites[i], t)) list.Add(data.Sites[i].Position);
            return [.. list];
        });
        if (at.Length == 0) return 0;
        var me = world.Characters.Next[s].Position;
        int km = (int)MathF.Ceiling(Math.Max(1, Settings.NewsReach) * 1.6f);
        float best = float.MaxValue;
        foreach (var p in at)
        {
            float dx = me.X - p.X, dz = me.Z - p.Z;
            best = MathF.Min(best, MathF.Sqrt(dx * dx + dz * dz));
        }
        return CampRules.NewsRing(best, km);
    }

    /// <summary>
    /// How many of <paramref name="lines"/> (game business lines that start locked: the gate guards' drug-bust bribe, a rescued
    /// character's thanks) are unlocked for <paramref name="speaker"/> now. Our casual Talk To on their packages waits while one is open.
    /// </summary>
    internal static int UnlockedBusiness(World world, CharacterId speaker, IReadOnlySet<string> lines)
    {
        if (lines.Count == 0 || !world.Characters.TryResolveNext(speaker, out int slot)
            || world.Characters.Cold(slot)?.DialogueLocks is not { Count: > 0 } locks) return 0;
        int open = 0;
        foreach (var (line, locked) in locks)
            if (!locked && lines.Contains(line)) open++;
        return open;
    }

    /// <summary>
    /// Whether <paramref name="speaker"/> trades, hires or pays: from their own dialogue (their character record), or from the dialogue of the
    /// squad they are in (its template, as its leader or a member, as Meitou picks what they speak from). A job offer on a package they share
    /// with others waits for a speaker who does not, so their menu stays theirs.
    /// </summary>
    internal static bool DoesBusiness(World world, CharacterId speaker, BusinessSpeakers business)
    {
        if (!world.Characters.TryResolveNext(speaker, out int slot) || world.Characters.Cold(slot) is not { } cold) return false;
        if ((world.Uniques.RecordOf(speaker) ?? cold.RecordId) is { } record && business.Records.Contains(record)) return true;
        return cold.SquadId >= 0 && world.Squads.Find(cold.SquadId) is { } squad
            && (squad.Leader == speaker ? business.LeaderSquads : business.MemberSquads).Contains(squad.TemplateId);
    }

    internal sealed class BusinessSpeakers(IEnumerable<string>? records, IEnumerable<string>? leaderSquads = null, IEnumerable<string>? memberSquads = null)
    {
        public readonly HashSet<string> Records = new(records ?? [], StringComparer.Ordinal);
        public readonly HashSet<string> LeaderSquads = new(leaderSquads ?? [], StringComparer.Ordinal);
        public readonly HashSet<string> MemberSquads = new(memberSquads ?? [], StringComparer.Ordinal);
    }

    internal static bool AtRebirth(World world, CharacterId speaker)
    {
        if (LwState.RegisteredIn(world)?.Data is not { } data || !world.Characters.TryResolveNext(speaker, out int slot)) return false;
        int site = data.TownAt(world.Characters.Next[slot].Position);
        return site >= 0 && data.Sites[site].Record.Id == "18921-Newwworld.mod";
    }

    /// <summary>Alive and not in the squad: people don't gossip about where to hire someone who already walks with you, or who died at your side
    /// (SWEEP.md F19).</summary>
    internal static bool StillAbout(World world, string record) =>
        world.Uniques.StateOf(record) != Meitou.Simulation.Factions.UniqueState.Dead &&
        !(world.Uniques.Find(record) is { Handle.IsNone: false } entry && world.Characters.TryResolveNext(entry.Handle, out int slot) &&
            world.Characters.Cold(slot) is { IsPlayer: true });

    /// <summary>Whether the speaker is in a town people live and trade in, and which would have them. The game's own "entered a town" event
    /// also comes for wolf dens, ruins, labs and bandit camps (SWEEP.md F37).</summary>
    internal static bool LivedIn(World world, CharacterId speaker)
    {
        if (LwState.RegisteredIn(world)?.Data is not { } data || !world.Characters.TryResolveNext(speaker, out int slot)) return false;
        int site = data.TownAt(world.Characters.Next[slot].Position);
        if (site < 0 || site >= data.Sites.Count || !TownHeatSite.LivedIn(data.Sites[site])) return false;
        int owner = site < data.SiteFactions.Count ? data.SiteFactions[site] : -1;
        return owner >= 0 && owner < data.Factions.Count && owner != world.Player.Faction &&
            !WorldKinds.ComesForYou(data.Factions[owner].Name, data.Relations.Get(owner, world.Player.Faction));
    }

    /// <summary>Whether the speaker still serves the Shek Kingdom or Kral's Chosen: the packages exiles speak from are also worn by mercenary and
    /// shop guards who live in the Kingdom's towns, and more so with a mod like Universal Wasteland Expansion (a player's log, 2026-12-22: a
    /// guard in Squin had a word to send home that they "can't carry home").</summary>
    internal static bool OfTheKingdom(World world, CharacterId speaker)
    {
        if (!world.Characters.TryResolveNext(speaker, out int slot) || world.Characters.Cold(slot) is not { } cold) return false;
        var data = LwState.RegisteredIn(world)?.Data;
        return data is not null && cold.Faction >= 0 && cold.Faction < data.Factions.Count &&
            WorldKinds.OfTheKingdom(data.Factions[cold.Faction].Name, data.Factions[cold.Faction].Id);
    }

    static readonly HashSet<string> offerWhy = new(StringComparer.Ordinal);
    const double OfferWhyMetres = 10;

    /// <summary>Why a contract wasn't offered, to log.txt once per giver and reason (dialogue checks run every frame while hovering).
    /// Only for a giver the squad stands beside: after 0.43.3 Meitou asks everyone in sight whether they'd talk (its TalkCache), and a walk
    /// through a town would log the lot (roadmap 2.141). A reason that is the squad's own (<paramref name="squadWide"/>) is the same from
    /// everyone, so it's logged once (Meitou #3408, #3440: 11 and 14 givers in Squin, one after the other).</summary>
    internal static void OfferWhy(World world, CharacterId speaker, CharacterId asker, string topic, string why, bool squadWide = false)
    {
        if (MetresApart(world, speaker, asker) > OfferWhyMetres) return;
        string who = world.Characters.TryResolveNext(speaker, out int s) && world.Characters.Cold(s) is { } cold ? cold.Name : speaker.ToString();
        lock (offerWhy)
        {
            if (offerWhy.Count > 300 || !offerWhy.Add((squadWide ? "" : who) + "|" + topic)) return;
        }
        Log($"contract offer: {who} offers nothing on {topic}: {why}");
    }

    static float GroundDistance(World world, CharacterId who, int outlaw, bool offer = false)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(who, out int s) || OutlawCampsSystem.For(world) is not { } camps) return float.MaxValue;
        var p = table.Next[s].Position;
        return offer ? camps.DistanceToOffer(world, outlaw, p.X, p.Z) : camps.DistanceToGround(outlaw, p.X, p.Z);
    }

    /// <summary>Moving outlaw camps (OutlawCamps.cs), behind the "Outlaw camps" setting.</summary>
    static void RegisterCamps(ModContext c, List<CampCode> camps, CampNewsTable? news)
    {
        if (camps.Count == 0) return;
        if (news is not null)
        {
            if (news.Report > 0) c.AddDialogueEffect(news.Report, act =>
            {
                if (AtlasSystem.TrackPlaces)
                    OutlawCampsSystem.For(act.World)?.HeardCamp(act.World, act.Effect.Value, act.Speaker);
            });
            // gossip that points (where a camp is) and outlaws who react (days since the squad struck them); the outlaw is found by name
            OutlawCampsSystem.NewsTowns = news.Towns;
            foreach (var n in news.Outlaws)
            {
                // a successor's own codes (their contract's reach and pay) go by the outlaw whose ground they took over
                bool isSuccessor = camps.All(x => x.Name != n.Name) && camps.Any(x => x.Successor?.Name == n.Name);
                if ((camps.FirstOrDefault(x => x.Name == n.Name) ?? camps.FirstOrDefault(x => x.Successor?.Name == n.Name)) is not { } o)
                {
                    // a contract target with no roaming camp (the cannibal leaders in their village): every giver may offer it, no road bonus
                    if (n.Reach > 0) c.AddDialogueCondition(n.Reach, check => check.Matches(true));
                    if (n.NewsReach > 0) c.AddDialogueCondition(n.NewsReach, check => check.Matches(true));   // they stay home: everyone knows
                    if (n.Pay > 0) c.AddDialogueEffect(n.Pay, _ => { });
                    continue;
                }
                int index = o.Index;
                string who = isSuccessor ? o.Successor!.Character : o.Character;
                if (n.Successor > 0 && !isSuccessor)
                    c.AddDialogueCondition(n.Successor, check => check.Matches(OutlawCampsSystem.For(check.World)?.SuccessorLeads(check.World, index) == true));
                c.AddDialogueCondition(n.Town, check => check.Compare(OutlawCampsSystem.For(check.World)?.CampTown(index) ?? 0));
                c.AddDialogueCondition(n.Dir, check => check.Compare(OutlawCampsSystem.For(check.World)?.CampDir(index) ?? 0));
                if (n.Reach > 0)
                    c.AddDialogueCondition(n.Reach, check =>
                    {
                        if (o.Cave && OutlawCampsSystem.For(check.World)?.Unsettled(index) != false) return check.Matches(false);   // not in this world: nothing to log
                        if (OutlawCampsSystem.For(check.World)?.StillWanted(check.World, who) == false)
                        {
                            OfferWhy(check.World, check.Speaker, check.Subject, n.Name, $"{n.Name} is dead, caught or with the squad");
                            return check.Matches(false);
                        }
                        float d = GroundDistance(check.World, check.Speaker, index, offer: true);
                        bool near = d == float.MaxValue || CampRules.InReach(d, Settings.ContractReach);
                        // cv test (2026-12-13): no guard in Stoat offered a contract and nothing said why; once per giver and outlaw
                        if (!near) OfferWhy(check.World, check.Speaker, check.Subject, n.Name, $"{n.Name}'s ground is {d / CampRules.Km:0.0} km away (reach {Settings.ContractReach} km)");
                        return check.Matches(near);
                    });
                if (n.NewsReach > 0)
                    c.AddDialogueCondition(n.NewsReach, check =>
                    {
                        // gossip travels a region or two, not across the map; unknown distance: nothing said (never everywhere)
                        float d = GroundDistance(check.World, check.Speaker, index);
                        return check.Matches(d != float.MaxValue && CampRules.InReach(d, Math.Max(1, Settings.NewsReach)));
                    });
                if (n.InCave > 0)
                    c.AddDialogueCondition(n.InCave, check => check.Compare(check.World.Characters.TryResolveNext(check.Speaker, out int s) &&
                        OutlawCampsSystem.For(check.World)?.InTheirCave(index, check.World.Characters.Next[s].Position) == true ? 1 : 0));
                if (n.Pay > 0)
                    c.AddDialogueEffect(n.Pay, act =>
                    {
                        float d = GroundDistance(act.World, act.Speaker, index);
                        int road = Settings.DistancePay && d < float.MaxValue ? CampRules.DistanceBonus(act.Effect.Value, d) : 0;
                        int grown = Settings.GrowingBounties && OutlawCampsSystem.For(act.World) is { } camps
                            ? (int)Math.Round(act.Effect.Value * (isSuccessor ? camps.SuccessorGrowth(act.World, index) : camps.GrowthOf(act.World, index))) : 0;
                        if (road + grown <= 0) return;
                        act.World.Player.Money += road + grown;
                        string why = road > 0 && grown > 0 ? "for the long road and the price on their head" : road > 0 ? "for the long road" : "for the price on their head";
                        act.World.PostShown($"{road + grown} cats more {why}.");
                        if (Settings.LogChanges) Log($"contract extra: +{road} road ({d / CampRules.Km:0.0} km) +{grown} grown price, on {act.Effect.Value} for {o.Name}");
                    });
                if (n.Reprisal > 0)
                    c.AddDialogueCondition(n.Reprisal, check => check.Matches(OutlawCampsSystem.For(check.World)?.InReprisalOf(check.World, check.Speaker, index) == true));
                if (n.Tier > 0)
                    c.AddDialogueCondition(n.Tier, check => check.Compare(check.World.Uniques.StateOf(who) != Meitou.Simulation.Factions.UniqueState.Alive
                        ? 0 : OutlawCampsSystem.For(check.World)?.TierOf(check.World, index) ?? 0));
                c.AddDialogueCondition(n.Struck, check => check.Compare(check.World.Uniques.StateOf(who) != Meitou.Simulation.Factions.UniqueState.Alive
                    ? 1e6 : OutlawCampsSystem.For(check.World)?.DaysSinceStruck(check.World, index) ?? 1e6));
            }
            c.Log($"camp news: {news.Outlaws.Count} outlaws, {news.Towns.Count} towns");
        }
        c.AddSystem("lw-camps", ctx => new OutlawCampsSystem(camps, ctx.Find<PopulationSystem>(), ctx.Data).SetWildDraw(null), SystemAnchor.End);
        c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: outlaw camps"), _ => OutlawCampsSystem.Latest?.Shown.Text ?? "no world yet", hasField: false);
        c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: outlaw successors"), _ => !Settings.OutlawSuccessors ? "successors are off (the Squad record window's Settings tab)" : OutlawCampsSystem.Latest?.ShownSuccessors.Text ?? "no world yet", hasField: false);
        c.Log($"outlaw camps: {camps.Count} outlaws, {(Settings.OutlawCamps ? "on" : "off")}");
    }

    /// <summary>Rumours about named characters the squad killed (bleed-outs after its blow included, which Meitou's own state misses).</summary>
    static void RegisterNamedKills(ModContext c, List<NamedKillCode> named)
    {
        foreach (var n in named)
        {
            string name = n.Name;
            c.AddDialogueCondition(n.Killed, check => check.Matches(LwDeeds.For(check.World)?.Record.KilledNamed(name) == true));
            c.AddDialogueCondition(n.Days, check =>
            {
                double days = LwDeeds.For(check.World)?.Record.DaysSinceNamed(name, check.World.GameHours) ?? -1;
                return days >= 0 && check.Compare(days);
            });
        }
    }

    static void RegisterNotoriety(ModContext c, NotorietyTable? n)
    {
        if (n is null) return;
        var active = n.Titles.Where(t => t.RequiredRecord is null || c.Data.Find(t.RequiredRecord) is not null).ToArray();
        var rules = active.Select(t => new TitleRule(t.Id, t.Name, t.Scope, t.Stat, t.Faction, t.Targets, t.At, t.Legendary)).ToList();
        rules.Add(RivalsSystem.GrudgeTitle);
        c.AddSystem("lw-deeds", ctx =>
        {
            var available = rules.Any(r => r.Stat == "spar_wins") && !SparringResults.Observe(c)
                ? rules.Where(r => r.Stat != "spar_wins").ToList() : rules;
            return new LwDeedsSystem(available, ctx.Data) { Talk = ctx.Find<DialogueSystem>() };
        }, SystemAnchor.End);
        var activeIds = active.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var t in n.Titles.Where(t => t.Tale > 0))
        {
            string id = t.Id;
            bool available = activeIds.Contains(id);
            c.AddDialogueCondition(t.Tale, check => check.Matches(available && (t.Stat != "spar_wins" || SparringResults.Available) &&
                LwDeeds.For(check.World)?.Record.AnyHoldsTop(id) == true));
        }
        foreach (var t in n.Titles)
        {
            string id = t.Id;
            bool available = activeIds.Contains(id);
            c.AddDialogueCondition(t.Code, check => check.Matches(available && (t.Stat != "spar_wins" || SparringResults.Available) &&
                LwDeeds.For(check.World)?.Holds(check.World, check.Subject, id) == true));
        }
        c.AddDialogueCondition(n.HeatCondition, check => check.Compare(Settings.Heat ? LwDeeds.For(check.World)?.HeatFor(check.World, check.Speaker) ?? 0 : 0));
        c.AddDialogueEffect(n.HeatEffect, act => { if (Settings.Heat) LwDeeds.For(act.World)?.HeatEffect(act.World, act.Speaker, act.Effect.Value, act.Target); });
        c.AddUi(new StatsUi());
        NativeHudButton.Register(c, "twr", "TWR", "The Wasteland Remembers: squad record, jobs, Atlas and settings", StatsUi.NativeButtonActive,
            () => StatsUi.open = !StatsUi.open, Log);
        RecordHotkey.Install(c, new HarmonyLib.Harmony($"{LwMod.ModId}.recordhotkey"), Log, Settings.NativeRecordHotkey);
        CameraWatch.Register(c, Log);
        NetBridge.Register(c, Log);
        c.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: squad record"), _ =>
        {
            StatsUi.open = !StatsUi.open;
            c.Log("squad record:\n" + RecordHost.Panel + "\n\n" + RecordHost.CatalogText + "\n\nhistory:\n" + RecordHost.HistoryText);
            string build = DataBuild == HelperBuild ? $"build {HelperBuild}" : $"build {HelperBuild}, but the data is {DataBuild}: reinstall the folder";
            return (StatsUi.open ? "record window open (also written to log.txt)" : "record window closed") + "; " + build;
        }, hasField: false);
        c.Log($"notoriety: {rules.Count} titles, heat codes {n.HeatCondition}/{n.HeatEffect}");
    }

    internal static bool VictoryTalkAllowed(World world, CharacterId speaker, CharacterId target)
    {
        bool SquadMember(CharacterId id) =>
            world.Characters.TryResolveNext(id, out int slot) &&
            world.Characters.Cold(slot) is { IsPlayer: true } member && !OtherModsPeople.Runs(world, member);

        bool squadWon = SquadMember(speaker), squadLost = SquadMember(target);
        if (squadWon == squadLost) return true;
        return squadWon ? Settings.VictoryLines : Settings.EnemyVictoryLines;
    }

    static void RegisterVariables(ModContext c, List<VariableCode> variables, Dictionary<string, MomentCode>? variableMoments)
    {
        var moments = variableMoments ?? [];
        foreach (var v in variables)
        {
            string name = v.Name;
            c.AddDialogueCondition(v.Condition, check => check.Compare(LwState.For(check.World).Get(name)));
            moments.TryGetValue(name, out var moment);
            c.AddDialogueEffect(v.Set, act =>
            {
                var state = LwState.For(act.World);
                bool first = state.Get(name) == 0 && act.Effect.Value != 0;
                // the hand-in forgets the offer, so read the giver first (2.54: a courier errand's giver remembers it)
                var owed = LwCore.IsOpen(name, state.Get(name)) && !LwCore.IsOpen(name, act.Effect.Value) && act.Effect.Value > 0
                    ? JobsPage.Giver(state.Core, name) : null;
                state.Set(act.World, name, act.Effect.Value);
                if (first && LwCore.IsOpen(name, act.Effect.Value)) JobsPage.Accepted(act.World, state, name, act.Speaker);
                if (owed is { Actor: > 0 } && KindnessVoices.Current?.IsErrand(name) == true && LwDeeds.For(act.World) is { } deeds) KindnessWatch.Errand(act.World, deeds, owed, name, act.Target);
                if (first && moment is not null) RecapLink.Moment(moment.Caption, moment.Place, moment.Weight);
            });
            c.AddDialogueEffect(v.Add, act =>
            {
                var state = LwState.For(act.World);
                bool first = state.Get(name) == 0 && act.Effect.Value != 0;
                state.Add(act.World, name, act.Effect.Value);
                if (first && moment is not null) RecapLink.Moment(moment.Caption, moment.Place, moment.Weight);
            });
        }
    }

    /// <summary>
    /// Quests paid by the length of their route (the "Distance pay" setting): where the job was taken, where each step was done and where it
    /// is handed in are noted (quest variables "@route quest i x|z", in metres, saved with the rest), and the hand-in pays the same bonus
    /// as a contract on the route's length: nothing under 5 km, up to double at 25 km.
    /// </summary>
    static void RegisterQuestRoutes(ModContext c, List<QuestRouteCode>? routes)
    {
        const int MaxPoints = 12;
        foreach (var q in routes ?? [])
        {
            string key = "@route " + q.Quest;
            c.AddDialogueEffect(q.Leg, act =>
            {
                var state = LwState.For(act.World);
                if (Where(act.World, act.Speaker) is not { } at) return;
                int n = act.Effect.Value == 1 ? 0 : state.Get(key);
                if (n >= MaxPoints) return;
                state.Set(act.World, $"{key} {n} x", (int)MathF.Round(at.X / 10));
                state.Set(act.World, $"{key} {n} z", (int)MathF.Round(at.Z / 10));
                state.Set(act.World, key, n + 1);
            });
            c.AddDialogueEffect(q.Pay, act =>
            {
                var state = LwState.For(act.World);
                int n = state.Get(key);
                if (n == 0) return;
                state.Set(act.World, key, 0);
                if (!Settings.DistancePay || Where(act.World, act.Speaker) is not { } end) return;
                var points = new List<(float X, float Z)>();
                for (int i = 0; i < n; i++) points.Add((state.Get($"{key} {i} x") * 10f, state.Get($"{key} {i} z") * 10f));
                points.Add((end.X, end.Z));
                float length = CampRules.RouteLength(points);
                int bonus = CampRules.DistanceBonus(act.Effect.Value, length);
                if (Settings.LogChanges) Log($"quest route: {q.Quest} {length / CampRules.Km:0.0} km, +{bonus} on {act.Effect.Value}");
                if (bonus <= 0) return;
                act.World.Player.Money += bonus;
                act.World.PostShown($"{bonus} cats more for the long road.");
            });
        }
    }

    static System.Numerics.Vector3? Where(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int s) ? world.Characters.Next[s].Position : null;

    static void RegisterTakes(ModContext c, List<TakeCode> takes)
    {
        foreach (var t in takes)
        {
            string item = t.Item;
            c.AddDialogueCondition(t.Code, check => check.Compare(ItemCount(BagOf(check.World, check.Subject), item)));
            c.AddDialogueEffect(t.Code, act => TakeItems(act, item, act.Effect.Value));
        }
    }

    /// <summary>How many of a job's item the whole squad carries (the living player characters' bags): the courier giver's "lost it? Here,
    /// another" line asks for 0, so it shows only once the item is really gone, never while anyone still has it (issue #31).</summary>
    static void RegisterSquadItems(ModContext c, List<TakeCode>? items)
    {
        foreach (var t in items ?? [])
        {
            string item = t.Item;
            c.AddDialogueCondition(t.Code, check => check.Compare(SquadCarries(check.World, item)));
        }
    }

    /// <summary>{"carries": item or [items]} in content: how many of those items the condition's character (the target unless the line says
    /// otherwise) has on them, worn and held gear included (Inventory.All covers every section and the bags in it). For reactions to what a
    /// traveller carries: trophy heads, the Holy Seal, stormgoggles, books.</summary>
    static void RegisterCarried(ModContext c, List<CarriedCode>? codes)
    {
        foreach (var t in codes ?? [])
        {
            var items = t.Items.ToHashSet(StringComparer.Ordinal);
            string? company = string.IsNullOrEmpty(t.Company) ? null : t.Company;
            c.AddDialogueCondition(t.Code, check => check.Compare(CarriedOn(check.World, check.Subject, items, company)));
        }
    }

    /// <summary>Whether somebody has them: enslaved, caged or carried. An escaped slave is nobody's.</summary>
    internal static bool Held(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int s) && world.Characters.Cold(s) is { } cold && Pursuit.Captive(cold);

    /// <summary>#3031: lookout calls named Land Bats "someone" not here to trade. True for a beast, false for a person or no one.</summary>
    internal static bool IsAnimal(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int s) && world.Characters.Cold(s) is { Animal: not null };

    /// <summary>Whether the side of <paramref name="them"/> has more people on their feet about them (100 m) than the speaker's band, by the
    /// game's own measure (more than 1.3 to one).</summary>
    internal static bool Outnumbered(World world, CharacterId speaker, CharacterId them)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(speaker, out int me) || table.Cold(me) is not { } own ||
            !table.TryResolveNext(them, out int you) || table.Cold(you) is not { } other) return false;
        int Standing(int at, Func<CharacterCold, bool> counts)
        {
            int n = 0;
            for (int i = 0; i < table.HighWater; i++)
                if (table.Next[i].Alive && table.Cold(i) is { Medical: not ({ Dead: true } or { Incapacitated: true }) } c && counts(c) &&
                    System.Numerics.Vector3.DistanceSquared(table.Next[i].Position, table.Next[at].Position) < 1000f * 1000f) n++;
            return n;
        }
        int band = own.SquadId < 0 ? 1 : Standing(me, c => c.SquadId == own.SquadId);
        return Standing(you, c => c.IsPlayer == other.IsPlayer && c.Faction == other.Faction && !OtherModsPeople.Runs(world, c)) > band * 1.3f;
    }

    /// <summary>#3031: <paramref name="who"/> carries someone not of their own faction: a captive, not a downed squadmate (the vanilla
    /// DC_CARRYING_SOMEONE_TO_ENSLAVE counts both, and Anti-Slavers called the squad slavers for carrying their own).</summary>
    internal static bool CarryingStranger(World world, CharacterId who)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(who, out int s) || table.Cold(s) is not { Carrying.IsNone: false } carrier) return false;
        return !table.TryResolveNext(carrier.Carrying, out int b) || table.Cold(b) is not { } body || body.Faction != carrier.Faction;
    }

    /// <param name="company">Only items of that manufacturer (ItemInstance.CompanyId), e.g. Cross: the Meitou blades only bosses carry.</param>
    internal static long CarriedOn(World world, CharacterId who, IReadOnlySet<string> records, string? company = null) =>
        BagOf(world, who)?.All().Where(i => records.Contains(i.Record) && (company is null || i.CompanyId == company)).Sum(i => (long)i.Quantity) ?? 0;

    /// <summary>Roadmap 2.52: the level of the best blade <paramref name="who"/> has equipped, or of the best armour piece they wear (0:
    /// none). The item level is the grade: blades Rusted Junk 5, Rusting Blade 10, Mid-Grade Salvage 15, Old Refitted 20, Refitted 25,
    /// Catun No.1 to 3 30 to 40, Mk I to III 50 to 60, Edge Type 1 to 3 70 to 80; armour Prototype 5, Shoddy 20, Standard 40, High 60,
    /// Specialist 80, Masterwork 95. Crossbows and items in the bag don't count.</summary>
    internal static long GearLevelOn(World world, CharacterId who, bool armour)
    {
        if (BagOf(world, who) is not { } bag) return 0;
        var kind = armour ? Meitou.Data.Fcs.FcsRecordType.Armour : Meitou.Data.Fcs.FcsRecordType.Weapon;
        long best = 0;
        foreach (var item in bag.All())
            if (item.Type == kind && Meitou.Simulation.Items.InventoryCommands.IsEquipmentSection(item.Section) && item.Level > best) best = item.Level;
        return best;
    }

    internal static long SquadCarries(World world, string itemRecord)
    {
        var table = world.Characters;
        long n = 0;
        for (int i = 0; i < table.HighWater; i++)
            if (table.Next[i].Alive && table.Cold(i) is { IsPlayer: true, Medical.Dead: false } c && !OtherModsPeople.Runs(world, c))
                n += ItemCount(c.Inventory, itemRecord);
        return n;
    }

    static Meitou.Simulation.Items.Inventory? BagOf(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int slot) ? world.Characters.Cold(slot)?.Inventory : null;

    static long ItemCount(Meitou.Simulation.Items.Inventory? bag, string record) =>
        bag?.All().Where(i => i.Record == record).Sum(i => (long)i.Quantity) ?? 0;

    // The same inventory is checked by the dialogue condition. A direct or stale effect may reach us
    // without the required stock, in which case leave the items the player does have in their bag.
    static void TakeItems(DialogueAct act, string itemRecord, int count)
    {
        var inventory = BagOf(act.World, act.Target);
        if (inventory is null || count <= 0 || ItemCount(inventory, itemRecord) < count) return;
        int taken = 0;
        for (; taken < count; taken++)
        {
            var found = inventory.All().FirstOrDefault(it => it.Record == itemRecord);
            if (found is null || !inventory.RemoveOne(found)) break;
        }
        if (Settings.LogChanges) Log($"took {taken} of {count} x {itemRecord}");
    }

    sealed record CodeTable(List<VariableCode> Variables, List<TakeCode> TakeItems, JobTable? Jobs, List<RumourCode>? Rumours, NotorietyTable? Notoriety,
        List<OutlawCode>? Outlaws, List<WarCode>? Wars, GossipTable? Gossip, WarTownTable? WarTowns, List<NamedKillCode>? NamedKills, List<CampCode>? Camps, CampNewsTable? CampNews,
        TemperamentTable? Temperaments, HuntersTable? Hunters, MemorialTable? Memorials, TrophyTable? Trophies = null, Dictionary<string, MomentCode>? VariableMoments = null, AtlasTable? Atlas = null, List<RaidCode>? Raids = null, List<QuestRouteCode>? QuestRoutes = null, TalkTable? Talk = null, MarchTable? Marches = null, FavourTable? Favours = null, List<NearPlaceCode>? NearPlaces = null, List<NearPlaceCode>? FarPlaces = null, string? Build = null, RivalTable? Rivals = null, NewsTable? News = null,
        List<TakeCode>? SquadItems = null, List<TakeCode>? HeldTargets = null, List<TakeCode>? NamedHeld = null, List<TakeCode>? AboutPeople = null, List<TakeCode>? Deeds = null, ContractOfferTable? ContractOffers = null, Dictionary<string, JobDetails>? JobDetails = null,
        List<CarriedCode>? Carried = null, int AtRebirth = 0, int LivedIn = 0, int Night = 0, int CarryingStranger = 0, int Outnumbered = 0, int Animal = 0, int Unheld = 0, SaidTable? Said = null, GearTable? Gear = null,
        BusinessTable? Business = null, GraveTable? Graves = null, int Pacifier = 0, List<string>? Silent = null,
        OwnBarTable? OwnBar = null, int OfTheKingdom = 0, int Tip = 0,
        JobGivers.Table? JobGivers = null, List<Been.Place>? Been = null, ScriptLock.Table? ScriptLock = null);
    /// <summary>
    /// Game business lines that start locked, and the condition that counts how many are unlocked for the speaker; and the condition that
    /// tells whether the speaker's character record does business (Speakers), which job offers on shared packages wait on.
    /// </summary>
    sealed record BusinessTable(int Code, List<string>? Roots = null, int SpeakerCode = 0, List<string>? Speakers = null,
        List<string>? LeaderSquads = null, List<string>? MemberSquads = null);
    sealed record ContractOfferTable(int Offer, int Handin, List<string> Targets);
    sealed record NearPlaceCode(string Town, int Code);
    sealed record MarchTable(int Marching);
    sealed record FavourTable(int Code, int Cap, int Alms = 0, int AlmsQuote = 0, int Truce = 0);
    /// <summary>Roadmap 2.81: the "said" effect on our Talk To roots' opening lines; its value indexes <see cref="Roots"/>.</summary>
    sealed record SaidTable(int Code, List<string>? Roots = null);
    /// <summary>Roadmap 2.52: the codes of the best equipped blade's and armour piece's level.</summary>
    sealed record GearTable(int Weapon = 0, int Armour = 0);
    sealed record TalkTable(int Code, Dictionary<string, int>? Features, int Victory = 0, int Spoke = 0);
    sealed record QuestRouteCode(string Quest, int Leg, int Pay);
    sealed record MomentCode(string Caption, string Place, int Weight);
    sealed record TrophyTable(string? Keepsake, string? Warrant = null, List<string>? Keepsakes = null);
    sealed record MemorialTable(int Mourn, int LossDays, int LossTown, int Feud, int Scar = 0, int SquadNear = 0, int TargetNear = 0,
        int VoicesAfterBattle = 0, int VoicesPatching = 0);
    sealed record HuntersTable(string Squad);
    sealed record TemperamentTable(int Once, int Mark, int Despised, List<string>? Titles, Dictionary<string, List<string>>? Despises, List<GiftCode>? Gifts,
        Dictionary<string, Dictionary<string, List<string>>>? Views = null, int Giver = 0, List<string>? Offers = null);

    /// <summary>Faction -> "admires" / "despises" / "fears" -> title names (the Atlas's faction pages).</summary>
    internal static Dictionary<string, Dictionary<string, List<string>>> TitleViews = [];
    sealed record GiftCode(int Code, string Item);
    sealed record WarTownTable(List<string> Factions, List<WarTownCode> Towns);
    sealed record WarTownCode(int Code, string Town);
    sealed record NamedKillCode(string Name, int Killed, int Days);
    sealed record GossipTable(int Code, int Dialogues, int Road = 0, int Civic = 0, int Uncounted = 0, int Delivery = 0, int Rival = 0, bool WrittenChance = false);
    sealed record OutlawCode(int Code, int Index, string Name);
    sealed record WarCode(int Code, string Faction, bool Player);
    sealed record NotorietyTable(int HeatCondition, int HeatEffect, List<TitleCode> Titles);
    sealed record TitleCode(int Code, string Id, string Name, string Scope, string Stat, string? Faction, List<string>? Targets, int At,
        bool Legendary, int Tale = 0, string? RequiredRecord = null);
    sealed record VariableCode(string Name, int Initial, int Condition, int Set, int Add);
    sealed record TakeCode(int Code, string Item);
    sealed record CarriedCode(int Code, List<string> Items, string? Company = null);
    sealed record JobTable(string Variable, int Cap, int CapCondition);
}

/// <summary>One world state the rumour lines talk about: its condition code, the state's record id and its name (for the log).</summary>
public sealed record RumourCode(int Code, string State, string Name);

/// <summary>The quest variables of one world: an <see cref="LwCore"/> plus the engine parts (messages, the world registry, the state hash).</summary>
public sealed class LwState
{
    public static Dictionary<string, int> Initial = [];
    static readonly ConditionalWeakTable<World, LwState> byWorld = new();
    readonly LwCore core = new(Initial);

    /// <summary>The state of the world that ticked last; the F10 rows read it (they run outside the tick).</summary>
    public static LwState? Latest { get; private set; }

    /// <summary>The state of a world: the one its system registered on the first tick, else a fresh one (a preview before the first tick).</summary>
    public static LwState For(World world) => byWorld.TryGetValue(world, out var s) ? s : new LwState();

    internal static LwState? RegisteredIn(World world) => byWorld.TryGetValue(world, out var state) ? state : null;

    internal static void Register(World world, LwState state)
    {
        byWorld.AddOrUpdate(world, state);
        Latest = state;
    }

    public LwCore Core => core;
    internal WitnessMemories? Witnesses { get; set; }
    internal TownRemarks? Remarks { get; set; }
    internal CompanionMemorials? Companions { get; set; }

    /// <summary>The world's population system and data (set by LwSystem; the war conditions read them).</summary>
    public PopulationSystem? Population { get; internal set; }

    public PopulationData? Data { get; internal set; }

    public int Get(string name) => core.Get(name);

    public void Set(World world, string name, int value) => Report(world, name, core.Set(name, value));

    public void Add(World world, string name, int delta) => Report(world, name, core.Add(name, delta));

    void Report(World world, string name, (int Before, int After) change)
    {
        // a set that changes nothing is not logged (Meitou #3077: an old save's Gate Folk logged "Gate Folk friend: 1 -> 1" over and over)
        if (LwMod.Settings.LogChanges && change.Before != change.After) LwMod.Log($"{name}: {change.Before} -> {change.After}");
        if (name == LwMod.JobVariable && LwMod.Settings.CapMessages && LwCore.CapMessage(change.Before, change.After, LwMod.Settings.JobCap) is { } m)
            world.PostShown(m);
    }

    sealed record QuestSummary(string Short, string Full);
    volatile QuestSummary jobSummary = new("not ready yet (a moment after loading)", "not ready yet");

    volatile JobRow[] jobRows = [];
    internal JobRow[] JobRows => jobRows;

    internal void PublishSummary(World world)
    {
        var (summary, full) = core.SummaryAndFullList(LwMod.Settings.JobCap);
        jobSummary = new(summary, full);
        var rows = Core.OpenJobs();
        foreach (var id in JobsPage.CargoJobs)
            if (core.Get(id) == EntrustedCargo.Owed) rows.Add((id, EntrustedCargo.Owed));
        JobsPage.Rows = jobRows = rows.Select(job => JobsPage.Row(world, Core, job.Name, job.Step)).ToArray();
    }

    /// <summary>One line for the F10 row; the full list from that tick goes to log.txt.</summary>
    public string Summary()
    {
        var snapshot = jobSummary;
        LwMod.Log($"open jobs: {snapshot.Full}");
        return snapshot.Short;
    }

    public void Write(BinaryWriter w)
    {
        core.Write(w);
        Witnesses?.Write(w);
        Companions?.Write(w);
        Remarks?.Write(w);
    }

    public void Read(BinaryReader r)
    {
        core.Read(r);
        Witnesses = WitnessMemories.Read(r);
        Companions = CompanionMemorials.Read(r);
        Remarks = TownRemarks.Read(r);
    }

    internal void Hash(ref StateHasher h)
    {
        var all = core.Ordered();
        h.Add(all.Count);
        foreach (var (k, v) in all) { h.Add(Rng.StableHash(k)); h.Add(v); }
        Witnesses?.Hash(ref h);
        Companions?.Hash(ref h);
        Remarks?.Hash(ref h);
    }
}

/// <summary>"Give up a job", queued from the F10 row and applied in the tick (the row itself must not touch the world).</summary>
public sealed record GiveUpJob(string Which) : SimCommand;

internal sealed record HearRumour(CharacterId Speaker, RumourTopic Topic) : SimCommand;

/// <summary>Squad roles: squad <paramref name="SquadId"/> escorts squad <paramref name="Target"/> (-1: escorts nobody). Saved in LwCore.</summary>
public sealed record SetEscort(int SquadId, int Target) : SimCommand;

/// <summary>The mod's system: owns the world's state, registers it with the handlers on the first tick, saves and hashes it.</summary>
public sealed class LwSystem(PopulationSystem? population, DialogueSystem? talk, PopulationData? data) : ITickSystem, IModSaveData, IStateHashed
{
    readonly LwState state = new();
    bool registered;

    // The last reported status. Meitou loads the mod afresh with each save (#2957: 11 loads, the whole roster logged each time, 280 lines),
    // so the first report after a load is one line for all of them and each change after it a line of its own.
    static readonly Dictionary<(int Index, string Name), int> OutlawDoing = [];
    static readonly string[] DoingNames = ["", "raiding", "lying low", "gathering men", "licking wounds"];

    /// <summary>Logs each outlaw's new activity when it changes (a play-test aid; the rumour lines read it directly).</summary>
    static void OutlawLog(World world)
    {
        if (!LwMod.Settings.LogChanges) return;
        foreach (var line in OutlawLines(OutlawDoing, LwMod.Outlaws
                .Select(o => (o.Index, Name: OutlawCampsSystem.LoggedAs(world, o.Index, o.Name)!, Doing: OutlawCampsSystem.DoingIn(world, o.Index)))
                .Where(o => o.Name is not null),
            world.GameHours / 24))
            LwMod.Log(line);
    }

    internal static List<string> OutlawLines(Dictionary<(int Index, string Name), int> reported, IEnumerable<(int Index, string Name, int Doing)> now,
        double day)
    {
        string What(string name, int doing) => doing == 0 ? $"none of {name} (jailed)" : $"{name} is {DoingNames[doing]}";
        bool first = reported.Count == 0;
        var lines = new List<string>();
        var all = new List<string>();
        foreach (var (index, name, doing) in now)
        {
            if (first) all.Add(What(name, doing));
            else if (!reported.TryGetValue((index, name), out int before) || before != doing)
                lines.Add(FormattableString.Invariant($"outlaw news: {What(name, doing)} (day {day:0.0})"));
            reported[(index, name)] = doing;
        }
        if (first && all.Count > 0) lines.Add(FormattableString.Invariant($"outlaw news: {string.Join("; ", all)} (day {day:0.0})"));
        return lines;
    }

    bool buildWarned;
    readonly Nicknames nicknames = new();
    int lastAnniversaryDay = -1;
    bool anniversariesFailed;

    public void SlowWorld(World world)
    {
        BountyReceipts.SettleWaiting(world);
        PlaytestLog.Observe(world);
        if (data is not null) state.Witnesses?.Look(world, data);
        if (data is not null) state.Remarks?.Look(world, data);
        if (Published.Due(world.Tick, 15)) state.PublishSummary(world);
        if (world.Tick % 900 == 0)
        {
            ActiveFeatures.LogChanges();
            OutlawLog(world);
        }
        if (world.Tick % 60 == 10 && LogTally.Day(world.GameHours) is { } summary) LwMod.Log(summary);
        if (world.Tick % 60 == 19 && (LwMod.Settings.Anniversaries || LwMod.Settings.SquadMemories) && LwDeeds.For(world) is { } deeds)
        {
            int day = GameDay.FromHours(world.GameHours);
            if (day != lastAnniversaryDay)
            {
                lastAnniversaryDay = day;
                // on by default from bx (the owner's call: a minor feature); an error turns off anniversaries alone for the session
                if (LwMod.Settings.Anniversaries && !anniversariesFailed)
                {
                    try { Anniversaries.Look(world, deeds.Record); }
                    catch (Exception e)
                    {
                        anniversariesFailed = true;
                        LwMod.Log($"anniversaries: switched off for this session after an error: {Trouble.Of(e)}");
                    }
                }
                if (LwMod.Settings.SquadMemories) SquadMemories.Look(world, deeds);
            }
        }
        if (world.Tick % 30 == 0 && Nicknames.Enabled && LwDeeds.For(world) is { } squadDeeds) nicknames.Look(world, squadDeeds);
        if (!buildWarned && world.Tick > 300)
        {
            buildWarned = true;
            // seen in play: a stale folder in Kenshi's mods made a whole session test the old build; the log said so, but nobody reads it mid-game
            if (LwMod.DataBuild != LwMod.HelperBuild)
                world.PostShown($"The Wasteland Remembers: the data (build {LwMod.DataBuild}) and code (build {LwMod.HelperBuild}) do not match. Copy the newest LivingWasteland folder into Kenshi's mods folder again.");
        }
        if (world.Tick % 60 == 40) Truces.Look(world);
        if (world.Tick % 150 == 70 && data is not null) Been.Look(world, data, state.Core);
        if (world.Tick % 60 == 30) Marches.Watch(world, population, data);
        if (world.Tick % 30 == 25) SquadRoles.Refresh(world, state.Core);
        if (world.Tick % 150 == 60 && LwMod.Settings.TownCriers) Criers.Look(world, talk, data);
        if (talk is not null && LwMod.Settings.BarTalk && world.Tick % BarPass == 0) BarTalk(world);
        if (talk is not null && LwMod.Settings.Talk > 0 && world.Tick % BarPass == BarPass / 2)
        {
            debts.Look(world, talk);
            if (LwMod.Settings.Memorials) scars.Look(world, talk);
        }
        if (population is null || LwMod.Rumours.Count == 0 || world.Tick % 150 != 0) return;
        // the first poll of a world: whatever is already true happened before the mod was watching, so it is old news
        bool first = state.Core.Get(LwCore.RumoursStarted) == 0;
        int old = 0;
        foreach (var r in LwMod.Rumours)
        {
            if (!population.States.IsTrue(r.State)) continue;
            if (first) { state.Core.MarkOld(r.State); old++; }
            else if (state.Core.RecordSeen(r.State, world.GameHours) && LwMod.Settings.LogChanges)
                LwMod.Log($"rumour: '{r.Name}' is true from day {world.GameHours / 24:0.0}");
        }
        if (first)
        {
            state.Core.Set(LwCore.RumoursStarted, 1);
            LwMod.Log($"rumours: first look at this world, {old} subjects already true (old news)");
        }
    }

    // ---- bar talk (BarTalk.cs) ----
    const int BarPass = 90;                // ticks between passes (3 game seconds)
    const int BarLinesPerPass = 2;         // at most this many bars start a line in one pass
    const float BarRetrySeconds = 10;      // a bar where nobody had anything to say is tried again after this
    const int BarTalkEvent = 12;           // EV_BAR_TALK
    readonly BarPacer<CharacterId> bars = new();
    readonly OldDebts debts = new();
    readonly OldScars scars = new();
    int barLines;

    void BarTalk(World world)
    {
        var table = world.Characters;
        var hot = table.Previous;
        var players = new Dictionary<string, CharacterId>();
        var patrons = new Dictionary<string, List<CharacterId>>();
        var fighting = new HashSet<string>();              // buildings where one of the squad is in a fight (SWEEP.md F29)
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || hot[s].Dormant || table.Cold(s) is not { } cold) continue;
            if (world.Sight.BuildingOf(s) is not { } building) continue;
            if (cold.IsPlayer)
            {
                var listener = table.IdOf(s);
                if (cold.InCombat) fighting.Add(building);
                if (!OtherModsPeople.Runs(world, cold) && BarTalkRules.Listens(Pursuit.Captive(cold)) &&
                    WorldKinds.CanSpeak(hasBody: cold.Animal is null, unconscious: cold.Medical?.Incapacitated == true,
                        dead: cold.Medical?.Dead == true, playingDead: cold.Medical?.PlayingDead == true,
                        carried: !cold.CarriedBy.IsNone, inBed: Sleep.Is(world, listener)) && !CardTable.Busy(world, listener))
                    players.TryAdd(building, listener);
            }
            else if (!BarTalkRules.Speaks(cold.IsImprisoned, cold.InCombat, Enemy(cold.Faction)) || CardTable.Busy(world, table.IdOf(s)) || BathhouseGuests.QuietInBars(world, cold.SquadId)) continue;
            else if (patrons.TryGetValue(building, out var list)) list.Add(table.IdOf(s));
            else patrons[building] = [table.IdOf(s)];
        }

        float perSecond = 1f / world.TickSeconds;
        long buildingPause = (long)(LwMod.Settings.BarTalkPause * perSecond), npcPause = buildingPause * 4, retry = (long)(BarRetrySeconds * perSecond);
        int said = 0;
        foreach (var (building, player) in players)
        {
            if (said >= BarLinesPerPass) break;
            if (fighting.Contains(building) || !patrons.TryGetValue(building, out var here) || !bars.BuildingReady(building, world.Tick)) continue;
            bool spoke = false;
            foreach (var npc in BarPacer<CharacterId>.Order(here, world.Tick, building.Length))
            {
                if (!bars.NpcReady(npc, world.Tick) || Sleep.Is(world, npc)) continue;
                if (!TradeReputation.Remark(world, npc, player) && !TalkPacer.Exempt(() => BathhouseGuests.InBarTalk(() => talk!.FireEvent(world, npc, player, BarTalkEvent)))) continue;
                bars.Said(building, npc, world.Tick, buildingPause, npcPause);
                spoke = true;
                said++;
                LogTally.Add("bar lines");
                if (++barLines == 1 || barLines % 25 == 0) LwMod.Log($"bar talk: {barLines} lines so far (latest in {building})");
                break;
            }
            if (!spoke) bars.Nothing(building, world.Tick, retry);
        }
        if (world.Tick % (BarPass * 100) == 0) bars.Prune(world.Tick);

        bool Enemy(int faction) => data is not null && faction >= 0 && faction < data.Factions.Count &&
            data.Relations.Get(faction, world.Player.Faction) <= WorldKinds.HostileRelation;
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        if (!registered)
        {
            MoonscriptLink.Attach();
            LwState.Register(world, state);
            LogTally.BeginWorld(world.GameHours);
            ActiveFeatures.Publish(world);
            state.Population = population;
            state.Data = data;
            registered = true;
        }
        Speech.Flush(world);
        JobGivers.Look(world, state.Core);
        TestCaptive.Tick(world);
        if (PlayTest.On) { PlayTestShortcuts.SnapshotHighlights(world); PlayTestShortcuts.GuideTraders(world); }
        foreach (var c in commands)
        {
            if (PlayTest.On && c is PlayTestShortcuts.Shortcut shortcut) { PlayTestShortcuts.Apply(world, shortcut); continue; }
            if (c is DismissJob job) { JobsPage.Dismiss(world, state, job); continue; }
            if (c is TwrAsk ask) { NetBridge.Received(world, state, ask); continue; }
            if (c is HearRumour heard && GossipLink.Preview)
                GossipLink.Delivered(world, talk, data, heard.Speaker, heard.Topic);
            if (c is SetEscort e) { SquadRoles.SetEscortPreference(world, state.Core, e.SquadId, e.Target); continue; }
            if (c is not GiveUpJob g) continue;
            // review 2026-12-04: the F10 command takes the Jobs page's own route (the job's revision and its standing cost), so both
            // give up a job the same way; the raw variable reset stays only for a job the page can't resolve
            if (state.Core.FindOpenJob(g.Which) is { } open &&
                JobsPage.Dismiss(world, state, new DismissJob(state, open.Name, open.Step, state.Core.JobRevision(open.Name)) { Tick = world.Tick }))
            {
                LwMod.Log($"gave up: {open.Name} (F10)");
                continue;
            }
            string? gone = state.Core.GiveUp(g.Which, LwMod.JobVariable);
            LwMod.Log(gone is null ? $"give up: nothing matched '{g.Which}'" : $"gave up: {gone}");
            world.PostShown(gone is null ? "No open job matches that." : $"You give up the job: {gone}. Someone else can take it now.");
        }
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        state.Write(w);
        if (PlaytestLog.Enabled) PlaytestLog.Control("lw-state", "save section written");
    }
    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        state.Read(r);
        SquadRoles.ClearLegacyEscorts(state.Core);
        if (PlaytestLog.Enabled) PlaytestLog.Control("lw-state", "save section read");
    }
    public void Hash(ref StateHasher hasher) => state.Hash(ref hasher);
}

// Floating notices (shared by the Living Wasteland helper and Squad Record; the "Notices" setting): a short stack of messages drawn by the
// Squad record overlay (StatsPanel.cs) that fade after a few seconds:
// * a skill level gained: "Beep  Melee Attack 23" (one of the squad, the skill as Kenshi's skill screen names it, the new level);
// * a change in a faction's standing with you: "Holy Nation +3" in green, "-3" in red (factions you know of; a change of at least 1, shown
//   once the standing has held still a few seconds, so a fight's many small drops show as one).
// The first look at a character or a faction only takes its numbers in, so loading a save or recruiting someone never floods the screen.
// The simulation side (Watch) runs in the record's slow tick and only reads; the overlay reads the list under a lock with wall-clock times.
using System.Diagnostics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public static class Notices
{
    // CharacterStats.Stored (the trained level, without other mods' modifiers) is newer than this build's 0.17.3 floor: bound by
    // reflection, so an older Meitou keeps the indexer (no modifiers there to leave out).
    static readonly Func<CharacterStats, StatsEnumerated, float>? stored =
        typeof(CharacterStats).GetMethod("Stored", [typeof(StatsEnumerated)]) is { ReturnType: var rt } m && rt == typeof(float)
            ? m.CreateDelegate<Func<CharacterStats, StatsEnumerated, float>>() : null;

    /// <summary>A skill's trained level where Meitou can tell it apart from modifiers; the shown level otherwise.</summary>
    internal static float Trained(CharacterStats stats, StatsEnumerated stat) => stored is { } f ? f(stats, stat) : stats[stat];

    public enum Kind { Skill, Up, Down, Controls, Grave }
    public sealed record Notice(string Text, Kind Kind, long At);

    public static readonly string[] Modes = ["Skills and standing", "Skills only", "Standing only", "Off"];
    public static volatile string Mode = Modes[0];
    public static readonly string[] Places = ["Top centre", "Left side", "Right side"];
    public static volatile string Place = Places[0];
    public const double ShowSeconds = 6, FadeSeconds = 1.2, GraveSeconds = 15;

    /// <summary>How long a notice of this kind stays: a grave's suggestion lingers (the player's request, 2026-12-13: a RimWorld-style
    /// prompt), the rest are brief.</summary>
    public static double Seconds(Kind kind) => kind == Kind.Grave ? GraveSeconds : ShowSeconds;
    const int Max = 6;

    static readonly Stopwatch clock = Stopwatch.StartNew();
    static readonly List<Notice> shown = [];
    static volatile int shownCount;
    internal static bool HasAny => shownCount > 0;
    public static double Now => clock.Elapsed.TotalSeconds;

    /// <summary>The notices still on screen, newest first, with their age in seconds.</summary>
    public static List<(Notice N, double Age)> Current()
    {
        if (shownCount == 0) return [];
        double now = Now;
        lock (shown)
        {
            for (int i = shown.Count - 1; i >= 0; i--)
                if (now - shown[i].At / 1000.0 > Seconds(shown[i].Kind)) shown.RemoveAt(i);
            shownCount = shown.Count;
            if (shown.Count == 0) return [];
            var result = new List<(Notice N, double Age)>(shown.Count);
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                var n = shown[i];
                result.Add((n, now - n.At / 1000.0));
            }
            return result;
        }
    }

    static void Add(string text, Kind kind)
    {
        lock (shown)
        {
            shown.Add(new Notice(text, kind, (long)(Now * 1000)));
            if (shown.Count > Max) shown.RemoveAt(0);
            shownCount = shown.Count;
            sent.Add((++serial, text, kind));
            if (sent.Count > Max) sent.RemoveAt(0);
            recent = null;
        }
    }

    // ---- multiplayer (NetBridge): a server's notices, numbered, for its players' screens ----

    static readonly List<(long Serial, string Text, Kind Kind)> sent = [];
    static long serial;
    static (long Serial, string Text, Kind Kind)[]? recent;
    static readonly string session = Guid.NewGuid().ToString("N");
    static string? takenSession;
    static long taken;

    /// <summary>The newest notices with their numbers, the same array until another is added (a server's world).</summary>
    internal static (string Session, (long Serial, string Text, Kind Kind)[] Items) Recent()
    {
        lock (shown) return (session, recent ??= sent.ToArray());
    }

    /// <summary>A player's game: shows the server's notices it has not shown yet. A first look (joining, or a new server) only notes
    /// where the numbers are, so joining never floods the screen.</summary>
    internal static void Take(string fromSession, IReadOnlyList<(long Serial, string Text, Kind Kind)> items)
    {
        bool first = takenSession != fromSession;
        takenSession = fromSession;
        if (first) { taken = items.Count == 0 ? 0 : items.Max(i => i.Serial); return; }
        foreach (var item in items.OrderBy(i => i.Serial))
        {
            if (item.Serial <= taken) continue;
            taken = item.Serial;
            lock (shown)
            {
                shown.Add(new Notice(item.Text, item.Kind, (long)(Now * 1000)));
                if (shown.Count > Max) shown.RemoveAt(0);
                shownCount = shown.Count;
            }
        }
    }

    internal static void ForgetServer() => takenSession = null;

    internal static void Controls(string text) => Add(text, Kind.Controls);

    static double lastAtlas = double.NegativeInfinity;

    /// <summary>A brief "Atlas updated" at the top when the squad overhears something new (the player's request, 2026-12-04); at most once
    /// a minute, and not when notices are off.</summary>
    internal static void AtlasUpdated()
    {
        if (Mode == Modes[^1] || Now - lastAtlas < 60) return;
        lastAtlas = Now;
        Add("Atlas updated", Kind.Controls);
    }

    /// <summary>With a keepsake (Trophies.Give): the squad can build a grave for the one who fell, and where to find it. Once per name a
    /// session, only when this build has graves and the setting allows them, and not when notices are off.</summary>
    internal static void Grave(string fallen)
    {
        if (Mode == Modes[^1] || !Graves.Buildable || !Graves.Allowed()) return;
        lock (graveNamed) if (!graveNamed.Add(fallen)) return;
        Add(GraveLine(fallen), Kind.Grave);
    }

    internal static string GraveLine(string fallen) => UiLanguage.Format("Honour {0} with a grave: build menu, Camping", fallen);

    static readonly HashSet<string> graveNamed = new(StringComparer.Ordinal);

    // Kenshi's names for the skills its skill screen shows (the stats that only mirror another, or that it never shows, are left out).
    internal static readonly Dictionary<StatsEnumerated, string> SkillNames = new()
    {
        [StatsEnumerated.Strength] = "Strength", [StatsEnumerated.Dexterity] = "Dexterity", [StatsEnumerated.Toughness] = "Toughness",
        [StatsEnumerated.Perception] = "Perception", [StatsEnumerated.MeleeAttack] = "Melee Attack", [StatsEnumerated.MeleeDefence] = "Melee Defence",
        [StatsEnumerated.Dodge] = "Dodge", [StatsEnumerated.MartialArts] = "Martial Arts", [StatsEnumerated.Katanas] = "Katanas",
        [StatsEnumerated.Sabres] = "Sabres", [StatsEnumerated.Hackers] = "Hackers", [StatsEnumerated.HeavyWeapons] = "Heavy Weapons",
        [StatsEnumerated.Blunt] = "Blunt", [StatsEnumerated.Polearms] = "Polearms", [StatsEnumerated.Crossbows] = "Crossbows",
        [StatsEnumerated.FriendlyFire] = "Precision Shooting", [StatsEnumerated.Turrets] = "Turrets", [StatsEnumerated.Athletics] = "Athletics",
        [StatsEnumerated.Swimming] = "Swimming", [StatsEnumerated.Stealth] = "Stealth", [StatsEnumerated.Assassination] = "Assassination",
        [StatsEnumerated.Lockpicking] = "Lockpicking", [StatsEnumerated.Thieving] = "Thievery", [StatsEnumerated.Medic] = "Field Medic",
        [StatsEnumerated.Engineering] = "Engineer", [StatsEnumerated.Robotics] = "Robotics", [StatsEnumerated.Science] = "Science",
        [StatsEnumerated.SmithingWeapon] = "Weapon Smith", [StatsEnumerated.SmithingArmour] = "Armour Smith", [StatsEnumerated.SmithingBow] = "Crossbow Smith",
        [StatsEnumerated.Labouring] = "Labouring", [StatsEnumerated.Farming] = "Farming", [StatsEnumerated.Cooking] = "Cooking",
    };

    static readonly Dictionary<string, int[]> levels = new(StringComparer.Ordinal);   // character identity -> level per skill (-1 unknown)
    static readonly Dictionary<int, float> standing = [];                              // faction -> the relation last shown
    static World? seen;

    /// <summary>Looks at the squad's skills and the known factions' standing (every second or so) and adds notices for what went up or down.</summary>
    public static void Watch(World world, PopulationData? data)
    {
        if (!ReferenceEquals(seen, world)) { seen = world; levels.Clear(); standing.Clear(); moving.Clear(); rising.Clear(); }
        string mode = Mode;
        if (mode == "Off") return;
        if (mode != "Standing only" && !LevelUpNotifyLoaded) Skills(world);
        if (mode != "Skills only" && data is not null) Standing(world, data);
    }

    // A mod that shows its own popup for every skill level (WorldKinds.SkillPopupMod: Level Up Notify, Skill Level Up Info): with one
    // loaded, TWR's skill notices stand down (faction standing notices stay: they have none). Looked for again only when another assembly has loaded since (mods load in any order).
    static int assembliesSeen = -1;
    static bool levelUpNotify;
    static long nextLevelUpLook;

    internal static bool LevelUpNotifyLoaded
    {
        get
        {
            long now = Environment.TickCount64;
            if (now < nextLevelUpLook) return levelUpNotify;      // look again at most every 10 s
            nextLevelUpLook = now + 10_000;
            var all = AppDomain.CurrentDomain.GetAssemblies();
            if (all.Length == assembliesSeen) return levelUpNotify;
            assembliesSeen = all.Length;
            string? popups = WorldKinds.SkillPopupMod(all.Select(a => a.GetName().Name));
            bool found = popups is not null;
            if (found && !levelUpNotify) RecordHost.Log($"notices: {popups} is loaded; it shows skill levels, so ours stand down");
            return levelUpNotify = found;
        }
    }

    static void Skills(World world)
    {
        var table = world.Characters;
        var hot = table.Previous;
        for (int s = 0; s < hot.Length; s++)
        {
            // a corpse keeps its slot (Alive) and still takes blows while something eats it: the dead get no notices
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null, Medical: not { Dead: true }, Stats: { } stats } c ||
                OtherModsPeople.Runs(world, c)) continue;
            string key = LwDeeds.Identity(c);
            bool first = !levels.TryGetValue(key, out int[]? got);
            int[] was = got ?? (levels[key] = new int[(int)StatsEnumerated.End + 1]);
            foreach (var (stat, name) in SkillNames)
            {
                // the trained level: the indexer adds other mods' modifiers (KenZzz's Tired / Well rested scale every skill), and a
                // modifier coming off would read as a level gained in every skill at once
                int now = (int)MathF.Floor(Trained(stats, stat));
                int i = (int)stat;
                if (first || now <= was[i] || now > 100) { if (first || now < was[i]) was[i] = now; continue; }
                // a skill still climbing (several levels in one fight) shows once, at the level it reached, after holding 5 seconds
                var rk = (key, i);
                if (!rising.TryGetValue(rk, out var r) || r.Level != now) { rising[rk] = (now, world.Tick); continue; }
                if (world.Tick - r.Since < Settle && world.Tick >= r.Since) continue;
                Add(SkillLine(c.Name, name, now), Kind.Skill);
                was[i] = now;
                rising.Remove(rk);
            }
        }
    }

    internal static string SkillLine(string member, string skill, int level) =>
        UiLanguage.Format("{0}   {1} {2}", member, UiLanguage.Text(skill), level);

    static readonly Dictionary<(string, int), (int Level, long Since)> rising = [];   // (character, skill) -> the level it is climbing to
    static readonly Dictionary<int, (float Value, long Since)> moving = [];   // faction -> the value last seen and the tick it last changed
    const long Settle = 30 * 5;                                                // ticks a standing must hold still before its notice shows

    /// <summary>
    /// A faction's standing shows once it has settled: in a fight with a town every blow moves it, and a notice for each would bury the
    /// screen, so the changes add up while they keep coming and show as one ("United Cities  -17") once the number has held still 5 seconds.
    /// </summary>
    static void Standing(World world, PopulationData data)
    {
        int player = world.Player.Faction;
        if (player < 0) return;
        foreach (int f in world.Player.KnownFactions)
        {
            if (f < 0 || f >= data.Factions.Count || f == player) continue;
            float now = data.Relations.Get(player, f);
            if (!standing.TryGetValue(f, out float last)) { standing[f] = now; moving[f] = (now, world.Tick); continue; }
            if (!moving.TryGetValue(f, out var mv) || MathF.Abs(mv.Value - now) >= 0.01f) { moving[f] = (now, world.Tick); continue; }
            if (world.Tick - mv.Since < Settle && world.Tick >= mv.Since) continue;
            float delta = now - last;
            if (MathF.Abs(delta) < 1) continue;
            standing[f] = now;
            int d = (int)MathF.Round(delta);
            string name = data.Factions[f].Name;
            if (name.StartsWith("The ", StringComparison.Ordinal)) name = name[4..];
            Add($"{name}  {(d > 0 ? "+" : "")}{d}", d > 0 ? Kind.Up : Kind.Down);
        }
    }
}

// Squad roles (Living Wasteland only; the Squads tab of the Squad record window): Meitou 0.19's autonomous player squads
// (docs/simulation.md "Autonomous player squads"): a player squad switched autonomous runs a vanilla AI package, the way NPC squads do; the
// player's orders and jobs always come first and the squad picks the package up again after them; switch, package and home are saved with
// the squad by Meitou itself.
//
// The roles are vanilla packages (the game's own records): guard the home, guard it day and night, patrol nearby (defending only),
// rest at home, wander from town to town; and escort another of the player's squads: the vanilla "Bodyguard" contract (what a hired
// mercenary runs) aimed at that squad's leader, so it follows the squad and fights for it. Meitou keeps no contract target over a save and a
// running contract cannot be re-aimed. We save the link in LwCore using saved squad tags on Meitou versions that expose them.
// Older Meitou can keep the link during the current session. Refresh aims the escort again (autonomy off and on, which drops the old contract silently, then the contract) after a load, when the leader changes
// or after the contract runs out (older Meitou still renews before expiry). A home is the nearest finished building of the
// player's to the squad leader.
//
// The simulation side (Refresh, every second) only reads and publishes a snapshot; the window's buttons queue Meitou's own commands
// (SetSquadAutonomy, ChangeAi, SetSquadHome) through ModContext.Enqueue. Those types are found by name: on Meitou before 0.19 the tab says
// so and nothing else changes.
using System.Numerics;
using System.Linq.Expressions;
using System.Reflection;
using System.Globalization;
using System.Runtime.CompilerServices;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

public static class SquadRoles
{
    public sealed record Role(string Label, string? Package, string About);

    // "Patrol the town" (Group patrol town) is left out: in play it never started, as it needs a home in a town and the Home button can only
    // give a building of the player's.
    public static readonly Role[] Roles =
    [
        new("Off (your orders only)", null, "Only follows your orders, as in vanilla."),
        new("Guard home", "2823-gamedata.base", "Guards its home and sleeps there."),
        new("Guard home day and night", "51815-rebirth.mod", "Guards its home in shifts, day and night."),
        new("Patrol nearby (defend only)", "50852-rebirth.mod", "Patrols around its home. Fights only if attacked."),
        new("Rest at home", "96408-rebirth.mod", "Stays at home."),
        new("Wander from town to town", "2675-gamedata.base", "Travels from town to town."),
    ];

    public sealed record Row(int Id, string Label, int Members, bool Autonomous, int Role, string? Home, string? NearId, string? NearName,
        CharacterId Leader, int EscortOf, string? RunBy = null, string? EscortStatus = null);

    public const string EscortPackage = "5090-gamedata.base";       // Bodyguard: guard and follow the mission target, protect the squad, medic
    const float EscortHours = 24 * 60;
    const float GuardingDistance = 300;  // 30 m, in Meitou world units
    static readonly double renewalLead = typeof(Squad).Assembly.GetName().Version < new Version(0, 24, 3) ? 24 : 0;
    const string LegacyEscortPrefix = "@escort ";
    const string TaggedEscortKeyPrefix = "@escort-tag ";
    const string NextEscortId = "@escort-tag next";
    const string ModId = "LivingWastelandMeitou";
    public static string EscortKey(int squadId) => LegacyEscortPrefix + squadId;
    static string TaggedEscortKey(int id) => FormattableString.Invariant($"@escort-tag {id}");
    static readonly Dictionary<int, int> EmptyTagged = [];

    sealed class AimTick
    {
        public long? Tick;
        public bool TargetLost;
    }
    static readonly ConditionalWeakTable<Squad, AimTick> aimedAt = new();

    static readonly PropertyInfo? squadTags = typeof(Squad).GetProperty("ModTags") is { CanRead: true } tags &&
        typeof(IDictionary<string, string>).IsAssignableFrom(tags.PropertyType) ? tags : null;
    static readonly Func<Squad, IDictionary<string, string>?>? getSquadTags = CompileSquadProp<IDictionary<string, string>?>(squadTags);

    public static volatile IReadOnlyList<Row> Squads = [];
    public static volatile string? Problem;
    public static ModContext? Context;

    static readonly Type? AutonomyT = Find("Meitou.Simulation.Ai.SetSquadAutonomy"), HomeT = Find("Meitou.Simulation.Ai.SetSquadHome"),
        ChangeT = Find("Meitou.Simulation.Ai.ChangeAi"), ContractT = Find("Meitou.Simulation.Ai.StartContract");
    static readonly PropertyInfo? AutonomousP = typeof(Squad).GetProperty("Autonomous"), HomeP = typeof(Squad).GetProperty("AssignedHome"),
        OwnerP = typeof(Squad).GetProperty("AutonomyOwner"),
        // Meitou 0.22+: a squad another mod runs as people of its own (Fiefdom's guards, shops and homes); not one the player commands
        IndependentP = typeof(Squad).GetProperty("Independent");      // Meitou 0.22+: the mod that switched the squad's autonomy on
    static readonly Func<Squad, bool>? getAutonomous = CompileSquadProp<bool>(AutonomousP);
    static readonly Func<Squad, string?>? getHome = CompileSquadProp<string?>(HomeP);
    static readonly Func<Squad, string?>? getOwner = CompileSquadProp<string?>(OwnerP);
    static readonly Func<Squad, bool>? getIndependent = CompileSquadProp<bool>(IndependentP);
    static readonly PropertyInfo? AiP = typeof(Squad).GetProperty("Ai");
    static readonly Func<Squad, object?>? getAi = CompileObjectProp<Squad>(AiP);
    static readonly List<BuildSite> shelterScratch = [];
    static readonly object shelterGate = new();

    // Each binding's Type and its compiled delegates travel together in one immutable object, published with Volatile.Write after the
    // constructor has built every delegate. A reader does one Volatile.Read and uses only that local, so it never sees a half-bound set.
    internal sealed class BoardBinding
    {
        public readonly Type Type;
        public readonly Func<object, object?>? GetCurrent, GetContract;
        public readonly Func<object, CharacterId>? GetMissionTarget;
        public readonly Func<object, double>? GetContractEnd;

        public BoardBinding(Type type)
        {
            Type = type;
            GetCurrent = CompileDynamicProp<object?>(type, "Current");
            GetContract = CompileDynamicProp<object?>(type, "Contract");
            GetMissionTarget = CompileDynamicProp<CharacterId>(type, "MissionTarget");
            GetContractEnd = CompileDynamicProp<double>(type, "ContractEnd");
        }
    }

    internal sealed class IdBinding
    {
        public readonly Type Type;
        public readonly Func<object, string?>? GetId;

        public IdBinding(Type type)
        {
            Type = type;
            GetId = CompileDynamicProp<string?>(type, "Id");
        }
    }

    static BoardBinding? boardBinding;
    static IdBinding? contractBinding, currentBinding;

    internal static BoardBinding BoardFor(Type boardType)
    {
        var cached = Volatile.Read(ref boardBinding);
        if (cached is not null && cached.Type == boardType) return cached;
        var made = new BoardBinding(boardType);
        Volatile.Write(ref boardBinding, made);
        return made;
    }

    internal static IdBinding ContractIdFor(Type contractType)
    {
        var cached = Volatile.Read(ref contractBinding);
        if (cached is not null && cached.Type == contractType) return cached;
        var made = new IdBinding(contractType);
        Volatile.Write(ref contractBinding, made);
        return made;
    }

    internal static IdBinding CurrentIdFor(Type currentType)
    {
        var cached = Volatile.Read(ref currentBinding);
        if (cached is not null && cached.Type == currentType) return cached;
        var made = new IdBinding(currentType);
        Volatile.Write(ref currentBinding, made);
        return made;
    }

    static Func<Squad, T>? CompileSquadProp<T>(PropertyInfo? prop)
    {
        if (prop is null || !typeof(T).IsAssignableFrom(prop.PropertyType)) return null;
        var sq = Expression.Parameter(typeof(Squad), "sq");
        Expression body = Expression.Property(sq, prop);
        if (prop.PropertyType != typeof(T)) body = Expression.Convert(body, typeof(T));
        return Expression.Lambda<Func<Squad, T>>(body, sq).Compile();
    }

    static Func<TDecl, object?>? CompileObjectProp<TDecl>(PropertyInfo? prop)
    {
        if (prop is null) return null;
        var obj = Expression.Parameter(typeof(TDecl), "obj");
        return Expression.Lambda<Func<TDecl, object?>>(Expression.Convert(Expression.Property(obj, prop), typeof(object)), obj).Compile();
    }

    static Func<object, T>? CompileDynamicProp<T>(Type owner, string name)
    {
        if (owner.GetProperty(name) is not { } prop || !typeof(T).IsAssignableFrom(prop.PropertyType)) return null;
        var obj = Expression.Parameter(typeof(object), "obj");
        Expression body = Expression.Property(Expression.Convert(obj, owner), prop);
        if (prop.PropertyType != typeof(T)) body = Expression.Convert(body, typeof(T));
        return Expression.Lambda<Func<object, T>>(body, obj).Compile();
    }
    static readonly ConstructorInfo? autonomy = AutonomyT?.GetConstructors()
        .Where(c => c.GetParameters() is [{ ParameterType: var squad }, { ParameterType: var on }, .. var rest] &&
            squad == typeof(int) && on == typeof(bool) && rest.All(p => p.HasDefaultValue))
        .OrderBy(c => c.GetParameters().Length).FirstOrDefault();
    static readonly object?[] autonomyDefaults = autonomy?.GetParameters().Skip(2).Select(p => p.DefaultValue).ToArray() ?? [];
    public static bool Available => autonomy is not null && HomeT is not null && ChangeT is not null && ContractT is not null && AutonomousP is not null && HomeP is not null;

    static Type? Find(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetType(name, false) is { } t) return t;
        return typeof(Squad).Assembly.GetType(name, false);
    }

    static IDictionary<string, string>? Tags(Squad squad) => getSquadTags is not null ? getSquadTags(squad) : squadTags?.GetValue(squad) as IDictionary<string, string>;

    static int TagOf(Squad squad) => Tags(squad) is { } tags && tags.TryGetValue(ModId, out var tag) &&
        int.TryParse(tag, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : 0;

    /// <summary>The runtime squad id an escort preference points at (-1 for none). <paramref name="tagged"/> non-null selects the tagged
    /// engine's link table (tag -> squad id); null selects the legacy <c>@escort</c> keys. Keys are formatted on the stack, not allocated.</summary>
    internal static int EscortTargetOf(LwCore core, Squad squad, Dictionary<int, int>? tagged)
    {
        if (tagged is null)
        {
            Span<char> key = stackalloc char[32];
            LegacyEscortPrefix.AsSpan().CopyTo(key);
            return squad.Id.TryFormat(key[LegacyEscortPrefix.Length..], out int n, default, CultureInfo.InvariantCulture)
                ? core.GetSpan(key[..(LegacyEscortPrefix.Length + n)]) - 1
                : -1;
        }
        if (tagged.Count == 0) return -1;
        Span<char> taggedKey = stackalloc char[32];
        TaggedEscortKeyPrefix.AsSpan().CopyTo(taggedKey);
        int id = TagOf(squad);
        if (!id.TryFormat(taggedKey[TaggedEscortKeyPrefix.Length..], out int written, default, CultureInfo.InvariantCulture))
            return -1;
        int targetTag = core.GetSpan(taggedKey[..(TaggedEscortKeyPrefix.Length + written)]);
        return targetTag > 0 && tagged.TryGetValue(targetTag, out int targetSquad) && targetSquad >= 0 ? targetSquad : -1;
    }

    static int Identify(Squad squad, LwCore core, IReadOnlyList<Squad> squads)
    {
        int id = TagOf(squad);
        if (id > 0) return id;
        var tags = Tags(squad);
        if (tags is null || tags.ContainsKey(ModId)) return 0;
        // Account for a save that already has tags but has lost its counter.
        id = 1 + Math.Max(core.Get(NextEscortId), squads.Select(TagOf).DefaultIfEmpty().Max());
        if (id <= 0) return 0;
        tags.Add(ModId, id.ToString(CultureInfo.InvariantCulture));
        core.Set(NextEscortId, id);
        return id;
    }

    internal static void SetEscortPreference(World world, LwCore core, int escort, int target)
    {
        var squads = SquadManagement.PlayerSquads(world);
        if (escort == target || squads.FirstOrDefault(s => s.Id == escort) is not { } from) return;
        var to = squads.FirstOrDefault(s => s.Id == target);
        if (target >= 0 && to is null) return;
        if (squadTags is null)
        {
            core.Set(EscortKey(escort), target + 1);
            return;
        }

        int source = to is null ? TagOf(from) : Identify(from, core, squads);
        int destination = to is null ? 0 : Identify(to, core, squads);
        if (source > 0 && (to is null || destination > 0))
        {
            core.Set(TaggedEscortKey(source), destination);
            aimedAt.Remove(from);
        }
    }

    internal static void ClearLegacyEscorts(LwCore core)
    {
        // A numeric link in an old save lacks evidence of which player squads owned those numbers.
        foreach (var (key, value) in core.Ordered())
            if (value != 0 && key.StartsWith(LegacyEscortPrefix, StringComparison.Ordinal)) core.Set(key, 0);
    }

    /// <summary>The player's squads as the window shows them (read only).</summary>
    public static void Refresh(World world, LwCore core)
    {
        if (!Available) return;
        try
        {
            var rows = new List<Row>();
            var table = world.Characters;
            int player = world.Player.Faction;
            var squads = SquadManagement.PlayerSquads(world);
            // Null means an untagged engine (no ModTags API) and only that: on tagged Meitou an empty dictionary means nobody has a tag yet,
            // never "fall back to legacy @escort keys".
            Dictionary<int, int>? tagged = null;
            if (squadTags is not null)
            {
                Dictionary<int, int>? found = null;
                foreach (var s in squads)
                {
                    int tag = TagOf(s);
                    if (tag <= 0) continue;
                    found ??= [];
                    if (!found.TryAdd(tag, s.Id)) found[tag] = -1;
                }
                tagged = found ?? EmptyTagged;
            }
            bool sheltersCollected = false;
            lock (shelterGate)
            {
                try
                {
                    foreach (var sq in squads)
                    {
                        if (getIndependent is not null ? getIndependent(sq) : IndependentP?.GetValue(sq) is true) continue;
                        int alive = 0;
                        string? leaderName = null;
                        Vector3? at = null;
                        foreach (var id in sq.Members)
                        {
                            if (!table.TryResolveNext(id, out int s) || !table.Next[s].Alive || table.Cold(s) is not { Animal: null } c) continue;
                            alive++;
                            if (leaderName is null || id == sq.Leader) { leaderName = c.Name; at = table.Next[s].Position; }
                        }
                        if (alive == 0) continue;
                        if (!sheltersCollected)
                        {
                            CollectShelters(world, player, shelterScratch);
                            sheltersCollected = true;
                        }
                        bool auto = getAutonomous is not null ? getAutonomous(sq) : AutonomousP!.GetValue(sq) is true;
                        string? home = getHome is not null ? getHome(sq) : HomeP!.GetValue(sq) as string;
                        string? runBy = auto ? OtherOwner(getOwner is not null ? getOwner(sq) : OwnerP?.GetValue(sq) as string) : null;
                        string? package = auto ? CurrentPackage(sq) : null;
                        int role = auto ? Math.Max(1, Array.FindIndex(Roles, r => r.Package == package)) : 0;
                        if (auto && package is not null && Array.FindIndex(Roles, r => r.Package == package) < 0) role = -1;     // a package not ours
                        var (nearId, nearName) = at is { } p ? NearestIn(shelterScratch, p) : (null, null);
                        string label = sq.Name is { Length: > 0 } n ? n : $"{leaderName}'s squad";
                        int escortOf = EscortTargetOf(core, sq, tagged);
                        var lead = !sq.Leader.IsNone ? sq.Leader : sq.Members.FirstOrDefault();
                        rows.Add(new Row(sq.Id, label, alive, auto, role, home is null ? null : HomeName(world, home), nearId, nearName, lead, escortOf, runBy));
                    }
                }
                finally { shelterScratch.Clear(); }
            }
            // A target can temporarily have no row (for example when its members are off screen). Keep its assignment.
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.EscortOf < 0 || row.RunBy is not null || world.Squads.Find(row.Id) is not { } escort) continue;
                var target = rows.FirstOrDefault(x => x.Id == row.EscortOf && x.Id != row.Id);
                rows[i] = row with { EscortStatus = RefreshEscort(world, row, escort, target) };
            }
            if (!SameRows(rows, Squads)) Squads = rows;
            Problem = null;
        }
        catch (Exception e) { Problem = e.GetBaseException().Message; }
    }

    static bool SameRows(List<Row> next, IReadOnlyList<Row> prev)
    {
        if (next.Count != prev.Count) return false;
        for (int i = 0; i < next.Count; i++)
            if (next[i] != prev[i]) return false;
        return true;
    }

    /// <summary>Another mod that runs a squad's autonomy (Squad Autonomy's window, say), by a name the player knows; null when no mod or
    /// this one does. Such a squad is shown but left alone: switching it off or on here would take it from that mod.</summary>
    internal static string? OtherOwner(string? owner) => owner switch
    {
        null or "" or ModId => null,
        "dxseba.squadautonomy" => "Squad Autonomy",
        "fiefdom" => "Fiefdom",
        _ => owner,
    };

    static string RefreshEscort(World world, Row row, Squad escort, Row? target)
    {
        var attempt = aimedAt.GetOrCreateValue(escort);
        var table = world.Characters;
        if (target is null || !table.TryResolveNext(target.Leader, out int to) || !table.Next[to].Alive ||
            table.Next[to].Dormant || table.Cold(to)?.Medical?.Dead == true)
        {
            if (!attempt.TargetLost && Context is not null && LwMod.Settings.LogChanges)
                LwMod.Log($"squad roles: {row.Label} lost its escort target");
            attempt.TargetLost = true;
            return "target out of reach";
        }
        attempt.TargetLost = false;

        var (package, aim, end) = EscortContract(escort);
        var reason = !row.Autonomous ? "autonomy is off"
            : package != EscortPackage ? "no Bodyguard contract"
            : aim != target.Leader ? "target changed"
            : end <= world.GameHours ? "contract expired"
            : end - world.GameHours <= renewalLead ? "contract due to expire"
            : null;
        if (reason is not null)
        {
            if (Context is not null && (attempt.Tick is not long tick || world.Tick < tick || world.Tick - tick >= 30 * 10))
            {
                attempt.Tick = world.Tick;
                Aim(row.Id, target.Leader);
                if (LwMod.Settings.LogChanges) LwMod.Log($"squad roles: {row.Label} re-aimed at {target.Label} ({reason})");
            }
            return "starting";
        }

        return table.TryResolveNext(row.Leader, out int from) &&
            Vector3.DistanceSquared(table.Next[from].Position, table.Next[to].Position) <= GuardingDistance * GuardingDistance
            ? "guarding" : "catching up";
    }

    /// <summary>The squad's running contract, whom it is aimed at, and the game hour it ends.</summary>
    static (string? Package, CharacterId Aim, double Ends) EscortContract(Squad escort)
    {
        object? board = getAi is not null ? getAi(escort) : escort.GetType().GetProperty("Ai")?.GetValue(escort);
        if (board is null) return (null, CharacterId.None, 0);
        var binding = BoardFor(board.GetType());
        object? contract = binding.GetContract?.Invoke(board);
        if (contract is null) return (null, CharacterId.None, 0);
        string? package = ContractIdFor(contract.GetType()).GetId?.Invoke(contract);
        var aim = binding.GetMissionTarget is not null ? binding.GetMissionTarget(board) : CharacterId.None;
        double end = binding.GetContractEnd is not null ? binding.GetContractEnd(board) : 0;
        return (package, aim, end);
    }

    // Meitou added optional Independent/Owner arguments. Reflection needs their defaults supplied explicitly.
    static object? AutonomyCommand(int squadId, bool on) => autonomy?.Invoke([squadId, on, .. autonomyDefaults]);

    /// <summary>Aims an escort: autonomy off and on (the old contract goes without its end talk), then the Bodyguard contract on the leader.</summary>
    static void Aim(int squadId, CharacterId leader)
    {
        Send(AutonomyCommand(squadId, false));
        Send(AutonomyCommand(squadId, true));
        Send(Activator.CreateInstance(ContractT!, squadId, EscortPackage, EscortHours, (CharacterId?)leader));
    }

    static string? CurrentPackage(Squad sq)
    {
        object? board = getAi is not null ? getAi(sq) : sq.GetType().GetProperty("Ai")?.GetValue(sq);
        if (board is null) return null;
        var binding = BoardFor(board.GetType());
        object? current = binding.GetCurrent?.Invoke(board);
        if (current is null) return null;
        return CurrentIdFor(current.GetType()).GetId?.Invoke(current);
    }

    static void CollectShelters(World world, int player, List<BuildSite> target)
    {
        target.Clear();
        var known = OutpostMemories.For(world);
        foreach (var b in world.Buildings.All)
        {
            if (b.Complete && b.Owner == player && (known?.IsShelter(b) ?? b.Parent is null))
                target.Add(b);
        }
    }

    static (string?, string?) NearestIn(List<BuildSite> shelters, Vector3 at)
    {
        const float maxDistSq = 800f * 800f;
        (string? Id, string? Name, float DSq) best = (null, null, maxDistSq);
        for (int i = 0; i < shelters.Count; i++)
        {
            var b = shelters[i];
            float dSq = Vector3.DistanceSquared(b.Position, at);
            if (dSq < best.DSq) best = (b.Id, b.Name is { Length: > 0 } n ? n : "a building", dSq);
        }
        return (best.Id, best.Name);
    }

    /// <summary>The nearest finished building of the player's within 80 m of a point: (its id, its name).</summary>
    /// <summary>The player's own house nearest a squad, to offer as its home. The nearest thing they built was often a cage (seen on 2026-12-23).</summary>
    internal static (string?, string?) Nearest(World world, int player, Vector3 at)
    {
        var known = OutpostMemories.For(world);
        const float maxDistSq = 800f * 800f;
        (string? Id, string? Name, float DSq) best = (null, null, maxDistSq);
        foreach (var b in world.Buildings.All)
        {
            if (!b.Complete || b.Owner != player || !(known?.IsShelter(b) ?? b.Parent is null)) continue;
            float dSq = Vector3.DistanceSquared(b.Position, at);
            if (dSq < best.DSq) best = (b.Id, b.Name is { Length: > 0 } n ? n : "a building", dSq);
        }
        return (best.Id, best.Name);
    }

    static string HomeName(World world, string key) =>
        world.Buildings.Find(key) is { } b ? (b.Name is { Length: > 0 } n ? n : "a building") : "a town building";

    /// <summary>
    /// Gives any squad a contract (Meitou 0.19+ StartContract): a package aimed at a target character for some hours. Used to send a loaded
    /// pursuer at the player (vanilla's "Assault target squad (agg)"); false where the command does not exist (Meitou before 0.19).
    /// </summary>
    public static bool Contract(int squadId, string package, float hours, CharacterId target)
    {
        if (ContractT is null || Context is null) return false;
        Send(Activator.CreateInstance(ContractT, squadId, package, hours, (CharacterId?)target));
        return true;
    }

    /// <summary>The same with no target and so no employer, from inside a tick: the package runs in place of the squad's own for some hours.</summary>
    public static bool Contract(World world, int squadId, string package, float hours)
    {
        if (ContractT is null || Activator.CreateInstance(ContractT, squadId, package, hours, (CharacterId?)null) is not SimCommand order) return false;
        world.Defer(order with { Tick = world.Tick + 1 });
        return true;
    }

    /// <summary>Queues a command for the current tick (Meitou applies them in the order queued).</summary>
    static void Send(object? command)
    {
        if (command is SimCommand c && Context is { } ctx) ctx.Enqueue(c with { Tick = ctx.Tick });
    }

    /// <summary>The choices for a squad's role. Nonnegative choices index Roles. Negative choices encode the target squad ID.</summary>
    public static List<(int Index, string Label)> Choices(int squadId)
    {
        var list = Roles.Select((r, i) => (i, r.Label)).ToList();
        foreach (var target in Squads)
            if (target.Id >= 0 && target.Id != squadId) list.Add((~target.Id, $"Escort {target.Label}"));
        return list;
    }

    // what the player last picked for each squad, and when (wall clock): the window says "starting..." until the squad runs it, and says so
    // when it did not take (UI thread only)
    static readonly Dictionary<int, (string Label, DateTime At)> picked = [];

    /// <summary>What the Role button shows for a squad: what it runs, or what was just picked and is starting, or that it did not take.</summary>
    public static string RoleLabel(Row row)
    {
        if (row.RunBy is { } by) return $"Run by {by}";
        string now = row.EscortOf >= 0 ? $"Escort {Squads.FirstOrDefault(x => x.Id == row.EscortOf)?.Label ?? "a squad"}"
            : row.Role >= 0 ? Roles[row.Role].Label : "a package of its own";
        if (!picked.TryGetValue(row.Id, out var p) || p.Label == now)
            return row.EscortStatus is { } status ? $"{now} ({status})" : now;
        return (DateTime.UtcNow - p.At).TotalSeconds < 10 ? $"{p.Label} (starting...)" : $"{now} ({p.Label} did not take)";
    }

    /// <summary>Sets a squad's role from the drop-down: Off turns autonomy off; a package role switches it on and gives the package; an escort
    /// is saved (SetEscort) and aimed at once.</summary>
    public static void SetRole(int squadId, int choice)
    {
        var rows = Squads;
        if (!Available || rows.FirstOrDefault(r => r.Id == squadId) is not { } row || row.RunBy is not null) return;
        if (choice >= Roles.Length) return;
        // a multiplayer player's game: the server runs the squads; the choice goes up and the label says "starting..." here meanwhile
        if (NetBridge.Replica)
        {
            string? label = choice >= 0 ? Roles[choice].Label
                : rows.FirstOrDefault(r => r.Id != squadId && r.Id == ~choice) is { } escorted ? $"Escort {escorted.Label}" : null;
            if (label is not null && NetBridge.Send("squad-role", squadId.ToString(System.Globalization.CultureInfo.InvariantCulture), choice, 0))
                picked[squadId] = (label, DateTime.UtcNow);
            return;
        }
        if (choice < 0)
        {
            var target = rows.FirstOrDefault(r => r.Id != squadId && r.Id == ~choice);
            if (target is null) return;
            picked[squadId] = ($"Escort {target.Label}", DateTime.UtcNow);
            Send(new SetEscort(squadId, target.Id) { Tick = 0 });
            Aim(squadId, target.Leader);
            if (LwMod.Settings.LogChanges) LwMod.Log($"squad roles: {row.Label} -> escort {target.Label}");
            return;
        }
        if (row.EscortOf >= 0) Send(new SetEscort(squadId, -1) { Tick = 0 });
        var role = Roles[choice];
        picked[squadId] = (role.Label, DateTime.UtcNow);
        if (role.Package is null) { Send(AutonomyCommand(squadId, false)); return; }
        if (row.EscortOf >= 0) Send(AutonomyCommand(squadId, false));     // drop the escort contract first
        if (!row.Autonomous || row.EscortOf >= 0) Send(AutonomyCommand(squadId, true));
        Send(Activator.CreateInstance(ChangeT!, squadId, role.Package));
        if (LwMod.Settings.LogChanges) LwMod.Log($"squad roles: {row.Label} -> {role.Label} ({role.Package})");
    }

    /// <summary>The window's Home button: the nearest building of the player's becomes the squad's home (again: none).</summary>
    public static void ToggleHome(int squadId)
    {
        if (!Available || Squads.FirstOrDefault(r => r.Id == squadId) is not { } row || row.RunBy is not null) return;
        if (NetBridge.Replica) { NetBridge.Send("squad-home", squadId.ToString(System.Globalization.CultureInfo.InvariantCulture), 0, 0); return; }
        Send(Activator.CreateInstance(HomeT!, squadId, row.Home is not null ? null : row.NearId));
    }
}

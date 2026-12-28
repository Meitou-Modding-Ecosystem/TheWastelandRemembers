using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

/// <summary>Preserves the exact platoon matched by a live pursuit when the engine asks to remove it.</summary>
public static class PlatoonRetention
{
    internal enum Kind { Crew, Reprisal, Rival, Hired }

    // Mutated only in the serial slow-world phase. The veto reads this state at the engine's settled-tick boundary.
    sealed class Job(string tag)
    {
        internal string Tag { get; set; } = tag;
        internal Kind Kind;
        internal double From, Until;
        internal RivalsSystem.Rival? Rival;
    }

    static readonly ConditionalWeakTable<World, ConditionalWeakTable<Platoon, Job>> jobs = new();
    static readonly Type? kind = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.RemovalKind");
    static readonly int despawned = Value("PlatoonDespawned"), orphaned = Value("PlatoonOrphaned");
    // Meitou 0.47.0 (our PR, MeitouClient #3506): a squad of the wilds is about to be dropped for good; -1 on older ones
    static readonly int wildDropped = Value("WildSquadDropped");
    static readonly Type? veto = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.IRemovalVeto");

    /// <summary>Whether this Meitou asks before it drops a squad of the wilds.</summary>
    internal static bool AsksForWildSquads => wildDropped >= 0 && Hook is not null;

    internal static (Type Hook, MethodInfo Target)? Hook =>
        despawned >= 0 && orphaned >= 0 && veto is not null ? (veto, typeof(PlatoonRetention).GetMethod(nameof(Keep))!) : null;

    static int Value(string name) => kind is { IsEnum: true } && Enum.TryParse(kind, name, out object? value) ? Convert.ToInt32(value) : -1;

    static readonly Lazy<Type?> adapter = new(() =>
        veto is not null && PlatoonFates.BuildWatch() is { } watch && veto.IsAssignableFrom(watch) ? watch : null);

    internal static Type? BuildWatch() => adapter.Value;

    internal static void Track(World world, Platoon party, string tag, Kind purpose, double from, double until, RivalsSystem.Rival? rival = null)
    {
        if (BuildWatch() is null || Pursuit.ReadTag(party) != tag) return;
        var parties = jobs.GetOrCreateValue(world);
        if (!parties.TryGetValue(party, out var job))
        {
            job = new Job(tag);
            parties.Add(party, job);
            PlaytestLog.Event(world, "platoon retention", tag, "despawn protection armed", purpose.ToString());
        }
        job.Tag = tag;
        job.Kind = purpose;
        job.From = from;
        job.Until = until;
        job.Rival = rival;
    }

    internal static void Release(World world, Platoon party, string tag)
    {
        if (jobs.TryGetValue(world, out var parties) && parties.TryGetValue(party, out var job) && job.Tag == tag)
            job.Until = double.NegativeInfinity;
    }

    /// <summary>
    /// Whether the squad has to stay for a rival: <paramref name="actor"/> is one member of a squad of the wilds in the world,
    /// <paramref name="stored"/> a whole one that is out of it. Asked serially, and only read.
    /// </summary>
    static bool KeepWild(World world, CharacterId actor, StoredSquad? stored)
    {
        if (!LwMod.Settings.Rivals || RivalsSystem.For(world) is not { } rivals) return false;
        bool keep = false;
        if (stored is not null)
        {
            foreach (var m in stored.Members) if (rivals.StillNeeds(world, CharacterId.None, m.Cold)) { keep = true; break; }
        }
        else keep = world.Characters.TryResolveNext(actor, out int slot) && world.Characters.Next[slot].Alive &&
            world.Characters.Cold(slot) is { } cold && rivals.StillNeeds(world, actor, cold);
        if (keep) Interlocked.Increment(ref wildKept);
        return keep;
    }

    /// <summary>Called on a simulation worker for the orphan check. Pure read and no allocations.</summary>
    public static bool Keep(World world, int reason, int platoon, CharacterId actor, StoredSquad? stored)
    {
        if (reason == wildDropped && reason >= 0) return KeepWild(world, actor, stored);
        if (platoon < 0 || reason != despawned && reason != orphaned || !jobs.TryGetValue(world, out var parties) ||
            world.Platoons.Find(platoon) is not { Dead: false } party || !parties.TryGetValue(party, out var job) ||
            !(world.GameHours >= job.From && world.GameHours <= job.Until)) return false;

        bool active = job.Kind switch
        {
            Kind.Crew => LwMod.Settings.BountyHunters,
            Kind.Reprisal => LwMod.Settings.OutlawReprisals,
            Kind.Rival => LwMod.Settings.Rivals && job.Rival is { } r && r.PlatoonId == platoon &&
                (r.Phase == RivalsSystem.Phase.Recovering || r is { Told: true, Phase: RivalsSystem.Phase.Hunting } && world.GameHours < r.Next),
            Kind.Hired => LwMod.Settings.Rivals && job.Rival is { Told: true, Phase: RivalsSystem.Phase.Hunting } boss && world.GameHours < boss.Next,
            _ => false,
        };
        bool keep = active && Pursuit.ReadTag(party) == job.Tag;
        if (keep) Interlocked.Increment(ref kept[(int)job.Kind]);     // counted here, logged from the serial step (Report): no allocation
        return keep;
    }

    // How often the veto kept a party since the last report, by Kind. Written on workers with Interlocked, read and reset in Report.
    static readonly int[] kept = new int[4];
    static int wildKept;
    static double lastReport = double.NegativeInfinity;
    static WeakReference<World>? reportWorld;

    /// <summary>Serial step (Hunters.SlowWorld): logs how often Meitou asked to remove a party TWR still needed and was refused, at most once a
    /// game hour, so a play log shows the veto at work (issue #35: it has to be seen keeping a crew across a long walk and a load).</summary>
    internal static void Report(World world)
    {
        if (reportWorld is null || !reportWorld.TryGetTarget(out var seen) || !ReferenceEquals(seen, world))
            (reportWorld, lastReport) = (new WeakReference<World>(world), double.NegativeInfinity);   // a new game or a load: report afresh
        if (world.GameHours - lastReport < 1 && world.GameHours >= lastReport) return;
        int crews = Interlocked.Exchange(ref kept[(int)Kind.Crew], 0), reprisals = Interlocked.Exchange(ref kept[(int)Kind.Reprisal], 0),
            rivals = Interlocked.Exchange(ref kept[(int)Kind.Rival], 0) + Interlocked.Exchange(ref kept[(int)Kind.Hired], 0), wilds = Interlocked.Exchange(ref wildKept, 0);
        if (crews + reprisals + rivals + wilds == 0) return;
        lastReport = world.GameHours;
        if (wilds > 0) LwMod.Log($"platoon retention: Meitou was about to drop a squad of the wilds with a rival in it and was refused: {wilds} time(s) since the last note");
        if (crews + reprisals + rivals == 0) return;
        LwMod.Log($"platoon retention: Meitou asked to remove parties still on the hunt and was refused: bounty crew {crews}, reprisal {reprisals}, rival {rivals} time(s) since the last note");
    }
}

// A hunting rival reaches the squad (the user, 2026-12-19, after Jame's and Bric3d's reports: rivals announced as coming "often just get beat up
// by someone else on the way"). Most of a hunt happens off screen, where Meitou settles a meeting of two hostile parties by a draw on the
// square of their strengths and wipes the loser out: a lone survivor meeting a group of four loses about 94 times in 100. Two guards:
// - off screen (Meitou's IOffscreenFightRule, not in 0.17.3, so the system type is made at load when the running engine has it): a hunting
//   rival's party skips the fights of the road; the rival is bent on the squad and keeps clear of other trouble;
// - on screen: a hunting rival knocked down by anyone but the squad can't be finished off (the shield of Rivals.Escape.cs) and doesn't bleed
//   out; a blow from the squad lifts it, so a death in the squad's fight is still the squad's.
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    static readonly Type? fightRule = typeof(World).Assembly.GetType("Meitou.Simulation.Population.IOffscreenFightRule");
    static readonly Lazy<Type?> fightRuleAdapter = new(() => fightRule is null ? null :
        ObserverEmit.BuildFightRule(fightRule, typeof(RivalsSystem).GetMethod(nameof(JudgeRoad))!));

    /// <summary>OffscreenFightVerdict's values (Meitou.Simulation.Population).</summary>
    internal const byte FightAsUsual = 0, SkipFight = 1;

    /// <summary>Whether the running engine asks mods about off-screen fights (and the rule could be made).</summary>
    internal static bool RoadRuleAvailable => fightRuleAdapter.Value is not null;

    readonly HashSet<(string Rival, int Foe)> roadToldLog = [];

    internal static void RegisterRoadRule(ModContext context)
    {
        if (fightRuleAdapter.Value is not { } rule) return;
        context.AddSystem("lw-rival-road", _ => (ITickSystem)Activator.CreateInstance(rule)!, SystemAnchor.End);
    }

    /// <summary>For tests: a new instance of the made rule, or null on an engine without the hook.</summary>
    internal static ITickSystem? NewRoadRule() => fightRuleAdapter.Value is { } rule ? (ITickSystem)Activator.CreateInstance(rule)! : null;

    /// <summary>
    /// The off-screen fight rule: a hunting rival's party skips any fight on the way to the squad; any other meeting is the engine's. Serial
    /// phase; reads the world and changes nothing in it.
    /// </summary>
    public static byte JudgeRoad(World world, Platoon first, Platoon second)
    {
        if (!LwMod.Settings.Rivals || For(world) is not { failed: false } system) return FightAsUsual;
        var rival = system.Hunting(first) ?? system.Hunting(second);
        if (rival is null) return FightAsUsual;
        var foe = system.Hunting(first) == rival ? second : first;
        if (system.roadToldLog.Add((rival.Name, foe.Id)))
            LwMod.Log(FormattableString.Invariant($"rivals: {rival.Name} kept clear of a fight on the road (party {foe.Id}, faction {foe.Faction}) on the way to the squad"));
        return SkipFight;
    }

    /// <summary>The hunting rival whose party this is (by its tag, else the party last seen with them), or null.</summary>
    Rival? Hunting(Platoon p)
    {
        string? tag = Pursuit.ReadTag(p);
        foreach (var r in rivals)
            if (r.Active && r.Phase == Phase.Hunting && (tag is not null ? tag == TagOf(r) : r.PlatoonId == p.Id && p.Id >= 0)) return r;
        return null;
    }

    /// <summary>
    /// A hunting rival down without a blow from the squad: kept from death (flesh above the shield floor, blood above the recovery floor)
    /// until they get up or the squad strikes them.
    /// </summary>
    void ShieldOnTheRoad(World world, Rival rival, Meitou.Simulation.Bodies.MedicalState med, float bloodFloor)
    {
        if (rival.Exposed || !med.Incapacitated) return;
        if (!rival.RoadShielded)
        {
            rival.RoadShielded = true;
            LwMod.Log($"rivals: {rival.Name} is down on the way to the squad: shielded until up or struck by the squad");
        }
        Shield(med);
        if (med.Blood < bloodFloor) med.Blood = bloodFloor;
    }
}

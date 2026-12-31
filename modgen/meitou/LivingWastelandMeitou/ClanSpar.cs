// Meitou's own sparring (0.38 and later): in a hosted game, a fighter of one clan may challenge another clan's fighter to a friendly duel
// until knockout (Meitou.Simulation.Combat.Sparring, reached as World.Players.Sparring). Meitou itself keeps such a duel out of crimes and
// relations; TWR treats it as sport like a Sparring-mod spar (ArenaLink.Sport): no heat, no rival, no fight in the squad record. The
// members are internal, so they are read by reflection, looked up once; an engine without them (before 0.38) has no clan spars.
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class ClanSpar
{
    static readonly object gate = new();
    static bool looked, off;
    static PropertyInfo? players, sparring;
    static MethodInfo? opponent;
    static Func<World, int, int?>? standIn;

    /// <summary>For tests: answers the opponent of a slot (or none) in place of the engine.</summary>
    internal static void Bind(Func<World, int, int?>? opponentOf)
    {
        lock (gate) { standIn = opponentOf; off = false; }
    }

    /// <summary>Whether the running engine has clan sparring we can read (or a test stand-in is bound).</summary>
    internal static bool Available => standIn is not null || Find();

    /// <summary>The slot <paramref name="slot"/> is sparring against, or null.</summary>
    static int? Opponent(World world, int slot)
    {
        if (standIn is { } f) return f(world, slot);
        if (!Find()) return null;
        try
        {
            object? host = players!.GetValue(world);
            object? match = host is null ? null : sparring!.GetValue(host);
            return match is null ? null : opponent!.Invoke(match, [slot]) as int?;
        }
        catch (Exception e)
        {
            off = true;
            RecordHost.Log($"clan sparring: could not read Meitou's sparring ({e.GetBaseException().Message}); clan duels count as fights");
            return null;
        }
    }

    /// <summary>Whether a blow from <paramref name="striker"/> on <paramref name="victim"/> is between the two fighters of a clan duel.</summary>
    public static bool Pair(World world, CharacterId striker, CharacterId victim)
    {
        if (striker.IsNone || victim.IsNone || striker == victim) return false;
        var table = world.Characters;
        return table.TryResolveNext(striker, out int s) && table.TryResolveNext(victim, out int v) && Opponent(world, s) == v;
    }

    /// <summary>Whether a character is in a clan duel now.</summary>
    public static bool InSpar(World world, CharacterId id) =>
        !id.IsNone && world.Characters.TryResolveNext(id, out int s) && Opponent(world, s) is not null;

    static bool Find()
    {
        if (looked) return !off && opponent is not null;
        lock (gate)
        {
            if (looked) return !off && opponent is not null;
            looked = true;
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            players = typeof(World).GetProperty("Players", any);
            sparring = players?.PropertyType.GetProperty("Sparring", any);
            opponent = sparring?.PropertyType.GetMethod("Opponent", any, null, [typeof(int)], null);
            if (opponent?.ReturnType != typeof(int?)) opponent = null;
            if (opponent is not null) RecordHost.Log("clan sparring: found; duels between clans are sport, not fights");
            return opponent is not null;
        }
    }
}

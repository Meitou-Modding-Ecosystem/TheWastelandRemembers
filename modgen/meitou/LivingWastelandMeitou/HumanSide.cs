// Which player's side something happened to. Meitou 0.30+ can have several human factions in one game (World.Players), each with its own money
// and messages; World.Player is the first one's. Older clients have only that one.
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static class HumanSide
{
    static readonly PropertyInfo? roster = typeof(World).GetProperty("Players");
    static readonly MethodInfo? of = roster?.PropertyType.GetMethod("Of", [typeof(int)]);
    static readonly PropertyInfo? money = of?.ReturnType.GetProperty("Money") is { CanRead: true, CanWrite: true } m && m.PropertyType == typeof(long) ? m : null;
    static readonly MethodInfo? post = of is null ? null : typeof(World).GetMethod("Post", [of.ReturnType, typeof(string)]);

    /// <summary>The human side at this faction index, or null for the first one's (and for a faction nobody plays).</summary>
    static object? Side(World world, int faction)
    {
        if (money is null || faction < 0 || faction == world.Player.Faction || roster!.GetValue(world) is not { } players) return null;
        return of!.Invoke(players, [faction]);
    }

    internal static long Money(World world, int faction) =>
        Side(world, faction) is { } side ? (long)money!.GetValue(side)! : world.Player.Money;

    internal static void Pay(World world, int faction, long amount)
    {
        if (Side(world, faction) is { } side)
        {
            long now = (long)money!.GetValue(side)!;
            if (amount <= 0 || now <= long.MaxValue - amount) money.SetValue(side, now + amount);
        }
        else if (amount <= 0 || world.Player.Money <= long.MaxValue - amount) world.Player.Money += amount;
    }

    internal static void Post(World world, int faction, string message)
    {
        message = LineLanguage.Shown(message);
        if (post is not null && Side(world, faction) is { } side) post.Invoke(world, [side, message]);
        else world.Post(message);
    }
}

// Roadmap 2.88: quiet at the card table. PZA's Minigames (`pza.catcrawlers`) publishes who is sitting at an open table (the dealer and the
// player) through PZA.CatCrawlers.BarGamesApi.IsBusy(CharacterId) (its API version 1, so every release has it), and asks other mods to
// leave them be until the table closes. TWR then keeps its barks and bar talk off them, and the lookout calls through someone else.
// Read by reflection, so TWR loads the same with the mod or without it; nothing of theirs is changed or copied. Anything not where we
// expect it switches this off with one log line.
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class CardTable
{
    const string ApiType = "PZA.CatCrawlers.BarGamesApi";
    static Func<CharacterId, bool>? busy;
    static World? lookedFor;
    static bool off;

    /// <summary>True when <paramref name="id"/> is dealing or playing at an open table of PZA's Minigames now.</summary>
    public static bool Busy(World world, CharacterId id)
    {
        if (id.IsNone) return false;
        if (off) return false;
        if (!ReferenceEquals(lookedFor, world)) { lookedFor = world; busy = Find(); }
        if (busy is null) return false;
        try { return busy(id); }
        catch (Exception e)
        {
            off = true;
            busy = null;
            RecordHost.Log($"PZA's Minigames: asking who is at a card table failed ({e.GetBaseException().Message}); quiet at the table is off");
            return false;
        }
    }

    static Func<CharacterId, bool>? Find()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? type;
            try { type = assembly.GetType(ApiType, throwOnError: false); }
            catch { continue; }
            if (type is null) continue;
            var method = type.GetMethod("IsBusy", BindingFlags.Public | BindingFlags.Static, [typeof(CharacterId)]);
            if (method is null || method.ReturnType != typeof(bool))
            {
                off = true;
                RecordHost.Log("PZA's Minigames: found, but IsBusy(CharacterId) is not there; quiet at the table is off");
                return null;
            }
            RecordHost.Log("PZA's Minigames: found; TWR stays quiet around anyone at a card table");
            return method.CreateDelegate<Func<CharacterId, bool>>();
        }
        return null;
    }
}

// Flesh and Fear 0.3.0 and later (Workshop 3866101203), through its FleshAndFearApi, found by reflection so this mod loads the same with it or
// without it. It learns our rivals' names, so that somebody fears Vance and not all Drifters; it's told whom a rival beat in the fight that made
// them one, before they had a name; it tells us when somebody gets over a fear and what a need did to them. Older versions are read by their
// status effects alone (NeedsLink.cs). Its calls come from the simulation, on every machine alike, and it catches what a listener throws.
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class FearLink
{
    public const string TypeName = "FleshAndFear.FleshAndFearApi", Mod = "livingwasteland";

    static int assembliesSeen = -1;
    static Func<World, CharacterId, CharacterId, bool>? remember;
    static readonly HashSet<Type> joined = [];
    static readonly ConditionalWeakTable<World, Dictionary<CharacterId, (long Tick, string Cause)>> deaths = new();

    /// <summary>For tests: joins a stand-in with the same members, or none.</summary>
    internal static void Bind(Type? api)
    {
        remember = null;
        assembliesSeen = int.MaxValue;
        if (api is not null) Join(api);
    }

    /// <summary>For tests: looks the mod up again at the next call.</summary>
    internal static void Reset() => (remember, assembliesSeen) = (null, -1);

    /// <summary>Joins the two once its assembly is there (mods load in any order). Called at every rival pass: nothing but a count when nothing changed.</summary>
    internal static bool Find()
    {
        if (remember is not null) return true;
        if (assembliesSeen == int.MaxValue) return false;
        var all = AppDomain.CurrentDomain.GetAssemblies();
        if (all.Length == assembliesSeen) return false;
        assembliesSeen = all.Length;
        return all.Where(a => a.GetName().Name == "FleshAndFear").Select(a => a.GetType(TypeName, false)).LastOrDefault(t => t is not null) is { } api && Join(api);
    }

    static bool Join(Type api)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
        try
        {
            var name = api.GetMethod("NameFoes", flags, [typeof(string), typeof(Func<World, CharacterId, (string Key, string Name)?>)]);
            var defeat = api.GetMethod("RememberDefeat", flags, [typeof(World), typeof(CharacterId), typeof(CharacterId)]);
            var happened = api.GetEvent("Happened", flags);
            if (name is null || defeat?.ReturnType != typeof(bool) || happened?.EventHandlerType != typeof(Action<World, CharacterId, string, string>))
            {
                assembliesSeen = int.MaxValue;
                RecordHost.Log("Flesh and Fear: its FleshAndFearApi isn't the one we know; our rivals stay nameless to it");
                return false;
            }
            Func<World, CharacterId, (string Key, string Name)?> namer = (world, id) => RivalsSystem.For(world)?.FoeOf(world, id);
            name.Invoke(null, [Mod, namer]);
            if (joined.Add(api)) happened.AddEventHandler(null, (Action<World, CharacterId, string, string>)Happened);
            remember = defeat.CreateDelegate<Func<World, CharacterId, CharacterId, bool>>();
            RecordHost.Log("Flesh and Fear: our rivals are feared by name, and a fear overcome goes into History");
            return true;
        }
        catch (Exception e)
        {
            assembliesSeen = int.MaxValue;
            RecordHost.Log($"Flesh and Fear: not joined ({e.GetBaseException().Message})");
            return false;
        }
    }

    /// <summary>Whom a new rival beat down in the fight that made them one: that mod remembers it as this one person's doing.</summary>
    internal static void RememberDefeat(World world, CharacterId who, CharacterId foe)
    {
        if (!Find()) return;
        try { remember!(world, who, foe); }
        catch (Exception e)
        {
            Bind(null);
            RecordHost.Log($"Flesh and Fear: FleshAndFearApi threw ({e.GetBaseException().Message}); the link is off");
        }
    }

    static void Happened(World world, CharacterId who, string what, string about)
    {
        if (what == "overcame") RivalsSystem.For(world)?.FearOvercome(world, who, about);
        else if (SquadRecord.NeedPhrase(what == "died-thirst", what == "died-heat", what == "died-cold", what == "died-blood-poisoning") is { } cause)
            deaths.GetOrCreateValue(world)[who] = (world.Tick, cause);
    }

    /// <summary>What a need did to somebody who died just now, as that mod told it a moment before.</summary>
    internal static string? Cause(World world, CharacterId who) =>
        deaths.TryGetValue(world, out var told) && told.Remove(who, out var one) && world.Tick - one.Tick <= 60 ? one.Cause : null;
}

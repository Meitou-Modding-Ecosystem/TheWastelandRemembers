// Repopulate The Wasteland (Mazal, 0.38 and later): whether somebody is one of its growing children, read by reflection so this mod loads the same with
// it or without it (RepopulateTheWasteland.RepopulateApi, version 1: IsChild). A child there has its parents' race and a grown-up's record for the
// thirty days it takes to grow, so nothing else about it says so. Called from the serial step only, as that mod asks; everybody else reads Children.
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class RepopulateLink
{
    public const string AssemblyName = "RepopulateTheWasteland", TypeName = "RepopulateTheWasteland.RepopulateApi";

    static readonly object gate = new();
    static int assembliesSeen = -1;
    static bool off;
    static Func<World, CharacterId, bool>? isChild;

    /// <summary>For tests: a stand-in, or null for a game without that mod.</summary>
    internal static void Bind(Func<World, CharacterId, bool>? stand)
    {
        lock (gate) { isChild = stand; off = false; assembliesSeen = int.MaxValue; }
    }

    /// <summary>For tests: forgets the binding, so the next call looks for that mod again.</summary>
    internal static void Reset()
    {
        lock (gate) { isChild = null; off = false; assembliesSeen = -1; }
    }

    /// <summary>Whether a version of that mod that answers is loaded.</summary>
    public static bool Loaded => Find() is not null;

    /// <summary>Whether it calls this character a growing child; false without it.</summary>
    public static bool IsChild(World world, CharacterId who)
    {
        if (Find() is not { } ask) return false;
        try { return ask(world, who); }
        catch (Exception e)
        {
            lock (gate) { if (off) return false; off = true; }
            RecordHost.Log($"Repopulate The Wasteland: IsChild threw ({e.GetBaseException().Message}); the link is off");
            return false;
        }
    }

    static Func<World, CharacterId, bool>? Find()
    {
        if (off) return null;
        if (isChild is not null) return isChild;
        var all = AppDomain.CurrentDomain.GetAssemblies();
        if (all.Length <= Volatile.Read(ref assembliesSeen)) return null;
        lock (gate)
        {
            if (isChild is not null || off) return off ? null : isChild;
            assembliesSeen = all.Length;
            if (all.LastOrDefault(a => a.GetName().Name == AssemblyName) is not { } mod) return null;
            var found = Read(mod.GetType(TypeName, false));
            if (found is null)
            {
                off = true;
                RecordHost.Log("Repopulate The Wasteland: this version can't say who is a child (0.38 or later can); its children are taken for grown-ups");
                return null;
            }
            isChild = found;
            RecordHost.Log("Repopulate The Wasteland: its growing children are known as children");
            return isChild;
        }
    }

    internal static Func<World, CharacterId, bool>? Read(Type? type) =>
        type?.GetMethod("IsChild", BindingFlags.Public | BindingFlags.Static, null, [typeof(World), typeof(CharacterId)], null) is { } ask &&
        ask.ReturnType == typeof(bool) ? ask.CreateDelegate<Func<World, CharacterId, bool>>() : null;
}

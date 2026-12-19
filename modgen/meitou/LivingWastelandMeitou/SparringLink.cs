// Sparring for Meitou (Workshop 3842016392, 0.2.0 and later): its public SparringMeitou.SparringApi, read by reflection so this mod loads
// the same with it or without it. Two squadmates sparring is training, not a fight: their blows are sport (ArenaLink.Sport), no fight
// starts in the squad record, and one knocked out in a spar isn't "downed" for titles or History. API version 1: IsSparring(id) and
// IsSparHit(attacker, victim), safe to call from the simulation thread (an immutable snapshot published each tick). API version 2 adds
// prisoner bouts (a squad member against a prisoner from one of the squad's cages, or two prisoners): IsSparHit is false there, so the bout is
// read from PrisonerBoutOpponentOf(id). A bout is sport too: a prisoner beaten in one is no rival, and nobody's town heats for it. The
// ブルドッグ port (Workshop 3857271598) keeps this assembly and API, so it binds the same.
// Looked up on first use, not at load (mods load in any order); looked for again only when another assembly has loaded since.
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class SparringLink
{
    public const string AssemblyName = "SparringMeitou", TypeName = "SparringMeitou.SparringApi";

    static readonly object gate = new();
    static int assembliesSeen = -1;
    static long nextLook;   // Environment.TickCount64: without Sparring, look again at most every 10 s (Find runs on every hit)
    static bool off;
    static Func<CharacterId, bool>? sparring;
    static Func<CharacterId, CharacterId, bool>? sparHit;
    static Func<CharacterId, CharacterId>? boutOpponent;

    /// <summary>For tests: binds stand-ins (or nothing) instead of looking Sparring up.</summary>
    internal static void Bind(Func<CharacterId, bool>? isSparring, Func<CharacterId, CharacterId, bool>? isSparHit,
        Func<CharacterId, CharacterId>? prisonerBoutOpponentOf = null)
    {
        lock (gate) { sparring = isSparring; sparHit = isSparHit; boutOpponent = prisonerBoutOpponentOf; off = false; assembliesSeen = int.MaxValue; }
    }

    /// <summary>For tests: forgets the binding, so the next call looks Sparring up again.</summary>
    internal static void Reset()
    {
        lock (gate) { sparring = null; sparHit = null; boutOpponent = null; off = false; assembliesSeen = -1; nextLook = 0; }
    }

    /// <summary>Whether a blow from <paramref name="striker"/> on <paramref name="victim"/> is between two sparring partners, or the two
    /// fighters of a prisoner bout.</summary>
    public static bool SparHit(CharacterId striker, CharacterId victim)
    {
        if (striker.IsNone || victim.IsNone || striker == victim || !Find() || sparHit is not { } f) return false;
        try { return f(striker, victim) || boutOpponent is { } b && b(striker) == victim; }
        catch (Exception e) { Off(e); return false; }
    }

    /// <summary>Whether a character is in a spar or a prisoner bout now.</summary>
    public static bool IsSparring(CharacterId id)
    {
        if (id.IsNone || !Find() || sparring is not { } f) return false;
        try { return f(id) || boutOpponent is { } b && !b(id).IsNone; }
        catch (Exception e) { Off(e); return false; }
    }

    static bool Find()
    {
        if (sparring is not null) return !off;
        if (off) return false;
        long now = Environment.TickCount64;
        if (now < Volatile.Read(ref nextLook)) return false;
        Volatile.Write(ref nextLook, now + 10_000);
        var all = AppDomain.CurrentDomain.GetAssemblies();
        if (all.Length == Volatile.Read(ref assembliesSeen)) return false;
        lock (gate)
        {
            if (sparring is not null || off) return !off && sparring is not null;
            assembliesSeen = all.Length;
            var api = all.FirstOrDefault(a => a.GetName().Name == AssemblyName)?.GetType(TypeName, false);
            if (api is null) return false;
            try
            {
                int version = api.GetField("Version", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is int v ? v : 0;
                var isSparring = api.GetMethod("IsSparring", BindingFlags.Public | BindingFlags.Static, null, [typeof(CharacterId)], null);
                var isSparHit = api.GetMethod("IsSparHit", BindingFlags.Public | BindingFlags.Static, null, [typeof(CharacterId), typeof(CharacterId)], null);
                if (version < 1 || isSparring?.ReturnType != typeof(bool) || isSparHit?.ReturnType != typeof(bool))
                {
                    off = true;
                    RecordHost.Log($"Sparring: its API (version {version}) has no IsSparring/IsSparHit we can call; spars count as fights");
                    return false;
                }
                var bout = api.GetMethod("PrisonerBoutOpponentOf", BindingFlags.Public | BindingFlags.Static, null, [typeof(CharacterId)], null);
                sparHit = isSparHit.CreateDelegate<Func<CharacterId, CharacterId, bool>>();
                if (bout?.ReturnType == typeof(CharacterId)) boutOpponent = bout.CreateDelegate<Func<CharacterId, CharacterId>>();
                sparring = isSparring.CreateDelegate<Func<CharacterId, bool>>();
                RecordHost.Log(boutOpponent is null ? "Sparring: found; spars between squadmates are training, not fights"
                    : "Sparring: found; spars and prisoner bouts are training, not fights");
                return true;
            }
            catch (Exception e)
            {
                off = true;
                RecordHost.Log($"Sparring: could not bind its API ({e.GetBaseException().Message}); spars count as fights");
                return false;
            }
        }
    }

    static void Off(Exception e)
    {
        if (off) return;
        off = true;
        RecordHost.Log($"Sparring: its API failed ({e.GetBaseException().Message}); spars count as fights from now on");
    }
}

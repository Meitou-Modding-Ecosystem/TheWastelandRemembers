// PZA's Composer (Meitou-Modding-Ecosystem/PZAComposer, 0.2.4, API 2): one tempo for the big moments of every mod, a build-up, a peak and a quiet
// spell. A rival, a bounty crew, an outlaw's reprisal and a prisoner's friends ask it before they set out, so a hunt doesn't land on top of a
// Dustlife siege (roadmap 2.231; the user and PZA, 2026-12-30). It only says when: after a day and a half they come whatever it says, and a "no"
// never calls a hunt off. Without the Composer nothing changes.
//
// Found by reflection like the other links. Anything that does not match switches the link off with one log line.
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class ComposerLink
{
    public const string Source = "LivingWastelandMeitou";

    sealed record Api(PropertyInfo Active, PropertyInfo Cap, MethodInfo Propose, bool Placed, MethodInfo Ended);

    sealed class Turn
    {
        internal readonly Dictionary<string, (double Since, double Retry)> Waiting = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, double> Granted = new(StringComparer.Ordinal);     // told to go, and not seen out yet
        internal readonly HashSet<string> Out = new(StringComparer.Ordinal);                    // claims whose beat is running
    }

    static readonly ConditionalWeakTable<World, Turn> turns = new();
    static Api? api;
    static bool looked;

    static Api? Find()
    {
        if (looked) return api;
        looked = true;
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("PZA.Composer.Meitou.ComposerApi", throwOnError: false)).FirstOrDefault(t => t is not null);
        if (type is null) return null;
        Type s = typeof(string), d = typeof(double);
        Type[] plain = [s, s, s, s, d, typeof(bool), d, d, d, d, typeof(int), s, d], placed = [.. plain[..12], s, d];
        var at = type.GetMethod("ProposeAt", placed);
        var propose = at ?? type.GetMethod("Propose", plain);
        var ended = type.GetMethod("Ended", [s, s, d]);
        if (type.GetProperty("Active") is not { } active || type.GetProperty("Cap") is not { } cap || propose is null || ended is null)
        {
            RecordHost.Log("PZA's Composer is here but doesn't look as expected; hunts set out as before");
            return null;
        }
        RecordHost.Log("PZA's Composer found: rivals, bounty crews and the like ask it before they set out");
        return api = new Api(active, cap, propose, at is not null, ended);
    }

    /// <summary>For the tests: looks for the Composer again.</summary>
    internal static void Reset() => (api, looked) = (null, false);

    static Api? On() => Find() is { } a && a.Active.GetValue(null) is true ? a : null;

    static void Off(Exception e)
    {
        api = null;
        RecordHost.Log($"PZA's Composer link: calling it failed ({e.GetBaseException().Message}); hunts set out as before");
    }

    /// <summary>Whether this party was last told to wait.</summary>
    public static bool Waits(World? world, string claim) => world is not null && turns.TryGetValue(world, out var t) && t.Waiting.ContainsKey(BeatRules.Ask(claim));

    /// <summary>The one door for a party that is about to set out after the squad: the Composer's turn, then Rivalry Core's hostile slot. The slot is
    /// given back when the Composer says to wait, so nobody else is held up by one who isn't going.</summary>
    public static bool MaySend(World world, string claim, Beat beat)
    {
        if (StillWaits(world, claim) || !RivalryLink.MaySend(world, claim)) return false;
        if (MayStart(world, claim, beat)) return true;
        RivalryLink.Release(world, claim);
        return false;
    }

    /// <summary>Whether it was told to wait and it isn't time to ask again: no need to claim anything meanwhile.</summary>
    internal static bool StillWaits(World world, string claim)
    {
        if (!turns.TryGetValue(world, out var t) || !t.Waiting.TryGetValue(BeatRules.Ask(claim), out var w)) return false;
        double now = world.GameHours;
        return now >= w.Since && now < w.Retry && !BeatRules.Overdue(now, w.Since) && On() is not null;
    }

    /// <summary>Asks whether a party may set out now. False: not yet.</summary>
    internal static bool MayStart(World world, string claim, Beat beat)
    {
        string ask = BeatRules.Ask(claim);
        try
        {
            if (On() is not { } a) return true;
            var turn = turns.GetOrCreateValue(world);
            double now = world.GameHours;
            if (turn.Granted.TryGetValue(ask, out double go) && now >= go && now - go < BeatRules.GoHolds) { turn.Out.Add(claim); return true; }
            double since = turn.Waiting.TryGetValue(ask, out var w) && !BeatRules.Stale(now, w.Since) ? w.Since : now;
            if (since == now) turn.Waiting.Remove(ask);
            string answer = "", why = "";
            double retry = now + 1;
            double strength = Math.Min(beat.Intensity, a.Cap.GetValue(null) is double most ? most : 100);
            List<object> args = [Source, ask, beat.Kind, beat.Arc, strength, true, since, since + BeatRules.LongestWait + 1, beat.Hours, 1.0, beat.Ties, beat.Kind];
            if (a.Placed) args.Add(beat.Place);
            args.Add(now);
            if (a.Propose.Invoke(null, [.. args]) is IReadOnlyDictionary<string, object> row)
            {
                answer = row.GetValueOrDefault("Answer") as string ?? "";
                why = row.GetValueOrDefault("Why") as string ?? "";
                if (row.GetValueOrDefault("RetryAt") is double at && double.IsFinite(at)) retry = Math.Max(at, now + 0.25);
            }
            if (answer == "wait" && !BeatRules.Overdue(now, since))
            {
                if (!turn.Waiting.ContainsKey(ask)) RecordHost.Log($"PZA's Composer: {ask} waits ({why})");
                turn.Waiting[ask] = (since, retry);
                return false;
            }
            bool waited = turn.Waiting.Remove(ask);
            if (answer == "go")
            {
                turn.Out.Add(claim);
                turn.Granted[ask] = now;
            }
            else a.Ended.Invoke(null, [Source, ask, now]);                  // they go anyway, and it needn't wait for us to ask again
            if (waited || answer != "go")
                RecordHost.Log(FormattableString.Invariant($"PZA's Composer: {ask} sets out after {now - since:0.0} hours ({(answer == "go" ? why : answer == "wait" ? "long enough" : why)})"));
            return true;
        }
        catch (Exception e)
        {
            Off(e);
            return true;
        }
    }

    /// <summary>Every pass, for one kind of our parties: those no longer out are over, and it's somebody else's turn.</summary>
    internal static void Keep(World world, string prefix, IReadOnlyCollection<string> outNow)
    {
        if (api is null && outNow.Count == 0) return;
        try
        {
            if (On() is not { } a) return;
            var turn = turns.GetOrCreateValue(world);
            foreach (string claim in outNow)
            {
                turn.Out.Add(claim);                                        // one from a save too: the Composer remembers it
                turn.Granted.Remove(BeatRules.Ask(claim));
            }
            foreach (string claim in PartyClaims.ToRelease(turn.Out, prefix, outNow))
            {
                turn.Out.Remove(claim);
                a.Ended.Invoke(null, [Source, BeatRules.Ask(claim), world.GameHours]);
            }
        }
        catch (Exception e) { Off(e); }
    }
}

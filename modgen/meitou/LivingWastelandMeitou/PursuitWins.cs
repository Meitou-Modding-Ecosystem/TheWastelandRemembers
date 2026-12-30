// What a bounty crew or an outlaw's men do once they have beaten the squad (SWEEP.md F7; the user, 2026-12-22: "Rob you, say some lines, and
// leave. Bonus if they mention previous encounters after beating you"). They used to stay and go for each one who got up, for three days.
//
// Won: they fought the squad in the last few hours (someone else's work is not theirs to rob), nobody of theirs is still fighting, someone of
// the side they fought lies near them, and nobody of the squad stands near. Then:
// - one of them says so (about the last time, if there was one), they take half that side's cats (5,000 at most; in co-op the beaten player's,
//   not the host's), and the job is done;
// - a second one has the last word a moment later, and the party walks off under a truce (Truces): whoever gets up is let be unless they strike;
// - out of the way (or off screen, or after six hours) it is let go, as one that has given up is.
// A bounty crew that leaves nobody on their feet bandages one of the squad first, so that one can see to the rest (the user, 2026-12-27; CrewMercy).
// Beat them yourself before they are gone and the cats come back; if someone else does, they don't. Who won and lost each time is kept in the
// squad's variables, for the lines here and for the opening words of the next party from the same town or outlaw.
// Robbing and bandaging are two settings, both on (the user, 2026-12-28). With only the bandaging on, a crew that finds somebody to bandage takes
// nothing, does that and leaves: staying, it would knock down the one it had just seen to. Otherwise, with the robbing off, they stay, as they always
// did. A party already on its way out still leaves.
using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

public static class PursuitWins
{
    public enum Stage { Hunting, Leaving, Gone }

    /// <summary>A party on the hunt: its tag, who sent it, how the news names it, and where the news puts it.</summary>
    /// <param name="Sender">The town, or the outlaw.</param>
    /// <param name="Who">"The bounty hunters Squin hired", "Kestrel's men".</param>
    public sealed record Party(string Tag, string Sender, string Who, string Place, bool Crew, int Key);

    const float Close = 800f, Standing = 2000f, Away = 3000f;     // world units (a tenth of a metre)
    const double LeaveWithin = 6, FoughtWithin = 3;               // game hours

    static string LeavingKey(string tag) => "@leaving " + tag;
    static string TakenKey(string tag) => "@leaving cats " + tag;
    static string WonKey(string sender) => "@hunters won " + sender;
    static string LostKey(string sender) => "@hunters lost " + sender;

    static string FoughtKey(string tag) => "@fought " + tag;              // the hour (+1) they last struck a squad member still up
    static string SideKey(string tag) => "@fought side " + tag;           // and whose (faction index + 1)
    static string DownsKey(string tag) => "@fought downs " + tag;         // how many of them the squad put down, and others did

    /// <summary>A party's fight with the squad so far: hits are seen as they land, and noted for the save each pass.</summary>
    sealed class Fight
    {
        public int Hour, Side = -1, Ours, Others, Blows;
        public bool Changed;
    }

    sealed class Fights
    {
        public readonly Dictionary<int, Fight> BySquad = [];
        public readonly Dictionary<string, Fight> ByTag = new(StringComparer.Ordinal);
    }

    static readonly ConditionalWeakTable<World, Fights> fights = new();

    static Fight FightOf(World world, LwCore core, string tag, Platoon? platoon)
    {
        var all = fights.GetOrCreateValue(world);
        if (!all.ByTag.TryGetValue(tag, out var fight))
        {
            int downs = core.Get(DownsKey(tag));
            all.ByTag[tag] = fight = new() { Hour = core.Get(FoughtKey(tag)), Side = core.Get(SideKey(tag)) - 1, Ours = downs / 1000, Others = downs % 1000 };
        }
        if (platoon is { SquadId: >= 0 } && (!all.BySquad.TryGetValue(platoon.SquadId, out var known) || known != fight))
        {
            foreach (int old in all.BySquad.Where(p => p.Value == fight).Select(p => p.Key).ToList()) all.BySquad.Remove(old);
            all.BySquad[platoon.SquadId] = fight;
        }
        if (fight.Changed)
        {
            fight.Changed = false;
            core.Set(FoughtKey(tag), fight.Hour);
            core.Set(SideKey(tag), fight.Side + 1);
            core.Set(DownsKey(tag), Math.Min(fight.Ours, 999) * 1000 + Math.Min(fight.Others, 999));
        }
        return fight;
    }

    /// <summary>A blow landed (Notoriety's OnHit): noted if a party on the hunt gave it to the squad, or took it.</summary>
    internal static void Hit(World world, in CombatHit hit, CharacterCold? attacker, CharacterCold victim)
    {
        if (!fights.TryGetValue(world, out var all) || all.BySquad.Count == 0 || hit.VictimWasIncapacitated) return;
        if (victim.IsPlayer)
        {
            if (attacker is not { IsPlayer: false } || !all.BySquad.TryGetValue(attacker.SquadId, out var theirs)) return;
            (theirs.Hour, theirs.Side, theirs.Changed) = (Math.Max(1, (int)world.GameHours + 1), victim.Faction, true);
        }
        else if (all.BySquad.TryGetValue(victim.SquadId, out var fight))
        {
            bool ours = attacker is { IsPlayer: true };
            if (ours) fight.Blows++;
            if (victim.Medical is not ({ Incapacitated: true } or { Dead: true })) return;
            if (ours) fight.Ours++; else fight.Others++;
            fight.Changed = true;
        }
    }

    // who had the first word, so someone else has the last (not saved: without it, whoever leads says it)
    static readonly ConditionalWeakTable<World, Dictionary<string, (CharacterId First, string Line)>> lastWords = new();

    /// <summary>How often parties from this town or outlaw beat the squad, and were beaten by it.</summary>
    public static (int Won, int Lost) History(World world, string sender)
    {
        var core = LwState.For(world).Core;
        return (core.Get(WonKey(sender)), core.Get(LostKey(sender)));
    }

    internal static bool IsLeaving(World world, string tag) => LwState.For(world).Core.Get(LeavingKey(tag)) != 0;

    /// <summary>One look at a party (each pass, before it is steered). Hunting: carry on as before.</summary>
    internal static Stage Look(World world, Platoon? platoon, Party party, List<(float X, float Z)> players, Func<float, float, bool>? sheltered)
    {
        if (LwState.RegisteredIn(world)?.Core is not { } core) return Stage.Hunting;
        int since = core.Get(LeavingKey(party.Tag));
        var fight = FightOf(world, core, party.Tag, platoon);
        if (since == 0)
        {
            bool rob = LwMod.Settings.HuntersRob, bandage = party.Crew && LwMod.Settings.CrewsBandage;
            if (!rob && !bandage || fight.Hour <= 0 || world.GameHours - (fight.Hour - 1) is not (>= -1 and <= FoughtWithin) ||
                !Won(world, platoon, sheltered, fight.Side)) return Stage.Hunting;
            bool tending = bandage && CrewMercy.Begin(world, core, platoon!, party.Tag, fight.Side);
            return rob || tending ? Win(world, core, platoon!, party, players, fight.Side, rob, tending) : Stage.Hunting;
        }

        // on their way out: beaten after all is told where every beaten party is
        if (platoon is not null && (platoon.Dead || Pursuit.Beaten(world, platoon))) return Stage.Hunting;
        double hours = world.GameHours - (since - 1);
        if (platoon is null || hours > LeaveWithin || hours < -1)
            return Done(world, core, party, platoon, platoon is null ? "no longer in the world" : FormattableString.Invariant($"{hours:0.0} hours on"));
        // just after a load they may not have been made again yet: where they stood in the save counts
        var here = platoon.State == PlatoonState.Loaded && world.Squads.Find(platoon.SquadId) is { } squad && Pursuit.MembersAt(world, squad) is { } at
            ? at : platoon.Position;
        var near = Pursuit.Nearest(players, here.X, here.Y);
        var from = new Vector2(near.X, near.Z);
        // the last of them counts: one who stayed behind to bandage somebody is still among the squad when the first is well away
        if (platoon.State == PlatoonState.Loaded && world.Squads.Find(platoon.SquadId) is { } crew && Pursuit.MembersAt(world, crew, from) is { } last) here = last;
        if (Vector2.Distance(from, here) >= Away && !CrewMercy.Tending(core, party.Tag))
            return Done(world, core, party, platoon, FormattableString.Invariant($"{Vector2.Distance(from, here) / 10:0} m off"));
        if (CrewMercy.Tend(world, core, platoon, party.Tag, party.Who, fight.Side, from, Away)) return Stage.Leaving;
        LastWord(world, platoon, party);
        Pursuit.WaitOutside(world, platoon, from, Away);
        return Stage.Leaving;
    }

    /// <summary>A party of theirs was beaten. By the squad: remembered for the next one, and what it had taken comes back (returns the cats).
    /// By someone else: neither.</summary>
    internal static long Beaten(World world, Party party, Platoon? platoon = null)
    {
        if (LwState.RegisteredIn(world)?.Core is not { } core) return 0;
        var fight = FightOf(world, core, party.Tag, platoon);
        bool ours = fight.Ours > 0 ? fight.Ours >= fight.Others : fight.Others == 0 && fight.Blows > 0;     // no blow put them down: bled out
        long back = ours ? Math.Max(0, core.Get(TakenKey(party.Tag))) : 0;
        if (ours) core.Add(LostKey(party.Sender), 1);
        if (back > 0) HumanSide.Pay(world, fight.Side, back);
        if (!ours) LwMod.Log($"pursuit: {party.Who} were beaten by someone else (put down {fight.Ours} by the squad, {fight.Others} by others)");
        if (platoon is not null) Truces.End(world, platoon.SquadId, "they are beaten");
        Forget(world, core, party.Tag);
        return back;
    }

    /// <summary>A party gave up, or never got there: nothing more to remember of its fight.</summary>
    internal static void Ended(World world, string tag)
    {
        if (LwState.RegisteredIn(world)?.Core is { } core) Forget(world, core, tag);
    }

    /// <summary>Whether a loaded party has won: none of it fighting, someone of the squad (of the side it fought, in co-op) down or crawling close by,
    /// nobody of the squad standing near.</summary>
    internal static bool Won(World world, Platoon? platoon, Func<float, float, bool>? sheltered, int side = -1)
    {
        if (platoon is not { State: PlatoonState.Loaded, Dead: false } || world.Squads.Find(platoon.SquadId) is not { } squad) return false;
        var table = world.Characters;
        var theirs = new List<Vector2>();
        foreach (var id in squad.Members)
        {
            if (!table.TryResolveNext(id, out int s) || !table.Next[s].Alive || table.Cold(s) is not { } c || Pursuit.Captive(c) ||
                c.Medical is { Dead: true } or { Incapacitated: true }) continue;
            if (c.InCombat) return false;
            theirs.Add(new Vector2(table.Next[s].Position.X, table.Next[s].Position.Z));
        }
        if (theirs.Count == 0) return false;
        bool down = false;
        for (int i = 0; i < table.HighWater; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: true, Animal: null } c || Pursuit.Captive(c) ||
                Children.Is(world, table.IdOf(i), c) || OtherModsPeople.Runs(world, c)) continue;   // a child left standing is no squad still fighting
            var at = new Vector2(table.Next[i].Position.X, table.Next[i].Position.Z);
            if (sheltered?.Invoke(at.X, at.Y) == true) continue;
            float distance = theirs.Min(t => Vector2.Distance(t, at));
            // one who crawls (a broken leg) or stays low counts as down: the game picks nobody like that for an ordered attack, so the party neither
            // fought on nor robbed, and stood about beside them for hours (seen on the test bench, 2026-12-23)
            if (c.Medical is { Dead: true } or { Incapacitated: true } or { Prone: true }) down |= distance <= Close && (side < 0 || c.Faction == side);
            else if (distance <= Standing) return false;
        }
        return down;
    }

    static Stage Win(World world, LwCore core, Platoon platoon, Party party, List<(float X, float Z)> players, int side, bool rob, bool tending)
    {
        long taken = rob ? BarkLines.Share(HumanSide.Money(world, side)) : 0;
        if (taken > 0) HumanSide.Pay(world, side, -taken);
        var (won, lost) = (core.Get(WonKey(party.Sender)), core.Get(LostKey(party.Sender)));
        core.Set(WonKey(party.Sender), won + 1);
        core.Set(LeavingKey(party.Tag), Math.Max(1, (int)world.GameHours + 1));
        core.Set(TakenKey(party.Tag), (int)taken);

        var squad = world.Squads.Find(platoon.SquadId)!;
        if (Pursuit.Speaker(world, squad, null) is { } first)
        {
            Speech.Say(world, first, BarkLines.Won(party.Crew, party.Sender, party.Key + won, won, lost, rob));
            if (!tending) lastWords.GetOrCreateValue(world)[party.Tag] = (first, BarkLines.Leaving(party.Key + won, taken));
            if (OneOf(world, side) is { } one) Truces.Begin(world, first, one, LeaveWithin, rob ? "robbed it and is leaving" : "beat it and is leaving");
        }
        string end = !rob ? "and left" : taken > 0 ? FormattableString.Invariant($"took {taken:N0} cats and left") : "found nothing worth taking and left";
        string comma = rob ? "," : "";
        HumanSide.Post(world, side, $"{party.Who} beat your squad{comma} {end}.");
        LwDeeds.For(world)?.Record.Note($"{party.Who} beat the squad{comma} {end}.");
        RecapLink.Moment(rob ? $"{party.Who} beat and robbed your squad." : $"{party.Who} beat your squad.", party.Place, 70);
        LwMod.Log(FormattableString.Invariant($"pursuit: {party.Who} won: took {taken} cats, leaving (beaten by them {won + 1} times, beat them {lost})"));

        var at = Pursuit.MembersAt(world, squad) ?? platoon.Position;
        var near = Pursuit.Nearest(players, at.X, at.Y);
        if (!CrewMercy.Tend(world, core, platoon, party.Tag, party.Who, side, new Vector2(near.X, near.Z), Away))
            Pursuit.WaitOutside(world, platoon, new Vector2(near.X, near.Z), Away);
        return Stage.Leaving;
    }

    static CharacterId? OneOf(World world, int side)
    {
        var table = world.Characters;
        for (int i = 0; i < table.HighWater; i++)
            if (table.Next[i].Alive && table.Cold(i) is { IsPlayer: true, Animal: null } c && c.Faction == side) return table.IdOf(i);
        return null;
    }

    static void LastWord(World world, Platoon platoon, Party party)
    {
        if (!lastWords.TryGetValue(world, out var words) || !words.Remove(party.Tag, out var word) ||
            world.Squads.Find(platoon.SquadId) is not { } squad) return;
        var who = Pursuit.Speaker(world, squad, null, not: word.First) ?? Pursuit.Speaker(world, squad, null);
        if (who is { } speaker) Speech.Say(world, speaker, word.Line);
    }

    static Stage Done(World world, LwCore core, Party party, Platoon? platoon, string why)
    {
        if (platoon is not null) Truces.End(world, platoon.SquadId, "they are gone");
        Forget(world, core, party.Tag);
        if (lastWords.TryGetValue(world, out var words)) words.Remove(party.Tag);
        LwMod.Log($"pursuit: {party.Who} are gone ({why})");
        return Stage.Gone;
    }

    static void Forget(World world, LwCore core, string tag)
    {
        foreach (string key in new[] { LeavingKey(tag), TakenKey(tag), FoughtKey(tag), SideKey(tag), DownsKey(tag), CrewMercy.Key(tag) }) core.Forget(key);
        if (!fights.TryGetValue(world, out var all) || !all.ByTag.Remove(tag, out var fight)) return;
        foreach (int squad in all.BySquad.Where(p => p.Value == fight).Select(p => p.Key).ToList()) all.BySquad.Remove(squad);
    }
}

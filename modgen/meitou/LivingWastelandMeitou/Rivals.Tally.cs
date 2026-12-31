// The rival who keeps count (roadmap 2.223; the user, 2026-12-30: memorable without being deadlier). Every rival's fights, limbs and dead are counted
// quietly; one at a time has enough of it to start a list, and brings it up: coming at the squad, over each of theirs it kills, and after the
// fight. That one never has enough of losing. The words are in TallyRules.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    internal enum Reckoning : byte { None, Beaten, Limb, Won }

    const double CountedFor = 1, BetweenShouts = 0.04;               // game hours: how long after a fight its dead still count; about six seconds
    sealed record Dead(CharacterId Id, string Faction, double At) { public readonly HashSet<Rival> By = []; }
    readonly List<Dead> dead = [];                                   // whom the squad killed this last hour (not saved)
    readonly Dictionary<Rival, int> stumpsBefore = [];               // the limbs they were short of when this fight began, a bit each
    readonly Dictionary<Rival, (int Said, double At)> shouts = [];   // in this fight

    static Tally TallyOf(Rival r) => new(r.Returns + (r.Exile || r.Guide ? 0 : 1), r.Wins, r.ArmsLost, r.LegsLost, r.FriendsLost);

    static int StumpBits(CharacterCold c) => Stumps(c).Aggregate(0, (bits, slot) => bits | 1 << slot);

    /// <summary>A rival's first blow of a fight, struck or taken: what they were already short of isn't this fight's doing.</summary>
    void FightBegins(World world, Rival r, CharacterId victim, CharacterCold cold, int part)
    {
        int bits = StumpBits(cold);
        if (r.Id == victim && part >= 0 && cold.Medical is { } med && part < med.Parts.Count && med.Parts[part].Template.LimbSlot is >= 0 and < 4 and var slot) bits &= ~(1 << slot);
        stumpsBefore[r] = bits;
        shouts.Remove(r);
    }

    /// <summary>The fight's cost in limbs. True if there was one.</summary>
    bool CountLimbs(Rival r, CharacterCold? cold)
    {
        if (!stumpsBefore.Remove(r, out int before) || cold is null) return false;
        int gone = StumpBits(cold) & ~before;
        r.ArmsLost += BitOperations.PopCount((uint)gone & 0b0011);
        r.LegsLost += BitOperations.PopCount((uint)gone & 0b1100);
        return gone != 0;
    }

    /// <summary>The squad killed somebody: one of theirs, to a rival in the fight or just out of it.</summary>
    internal void FriendLost(World world, CharacterId id, string faction)
    {
        if (!LwMod.Settings.Rivals) return;
        double now = world.GameHours;
        dead.RemoveAll(d => now - d.At > CountedFor || now < d.At);
        if (rivals.Any(r => r.Id == id) || dead.Any(d => d.Id == id)) return;
        dead.Add(new(id, faction, now));
        foreach (var r in rivals.Where(r => r.Holds).ToList())
            if ((inFight.Contains(r.Slot) || now - r.LastCounted <= CountedFor || now - r.Made <= CountedFor) && Mourn(world, r) && r.Counting) ShoutCount(world, r);
    }

    /// <summary>Puts the last hour's dead of their own people on a rival's count, each once.</summary>
    bool Mourn(World world, Rival r)
    {
        string theirs = EnglishNames.Faction(world.Characters.TryResolveNext(r.Id, out int s) && IsRival(world, r, r.Id) && world.Characters.Cold(s) is { } c ? FactionOf(c) : r.Faction);
        int more = dead.Count(d => EnglishNames.Faction(d.Faction) == theirs && d.By.Add(r));
        r.FriendsLost += more;
        return more > 0;
    }

    void ShoutCount(World world, Rival r)
    {
        var (said, at) = shouts.GetValueOrDefault(r);
        if (said >= TallyRules.FallenLines || said > 0 && world.GameHours - at < BetweenShouts || LwMod.Settings.Talk <= 0 || r.Phase != Phase.Hunting ||
            !world.Characters.TryResolveNext(r.Id, out int me) || world.Characters.Cold(me) is not { IsImprisoned: false, Medical: { Dead: false, Incapacitated: false } } ||
            NearestOfTheSquad(world, world.Characters.Next[me].Position, Earshot) is null || Speech.Wordless(world, r.Id)) return;
        shouts[r] = (said + 1, world.GameHours);
        Reckons(world, r, TallyRules.Fallen(TallyOf(r), said));
    }

    /// <summary>About to set out again: whether this is the one who starts a list.</summary>
    void StartCounting(World world, Rival r, CharacterCold cold)
    {
        var tally = TallyOf(r);
        if (r.Counting || r.Quit != Quit.No || r.Let == LetBe.Bandaged || LwMod.Settings.Talk <= 0 || !TallyRules.Starts(tally) || rivals.Any(o => o.Counting && o.Holds) ||
            WorldKinds.NeverSpeaks(cold.RecordId, false)) return;
        r.Counting = true;
        LogTally.Add("rivals keeping count");
        LwMod.Log($"rivals: {r.Name} keeps count from now on ({TallyRules.Items(tally)})");
        Tell(world, $"Word on the road: {r.Name} keeps a list of what your squad owes them: {TallyRules.Items(tally)}.", $"{r.Name} started keeping count: {TallyRules.Items(tally)}.", 0, road: true);
    }

    /// <summary>What they say as they come at the squad, for the one who keeps count.</summary>
    static string? CountGreeting(Rival r) => r.Counting ? TallyRules.Greeting(TallyOf(r), (ulong)Spread(r.Name + ":count", r.Returns + r.Wins, 100)) : null;

    /// <summary>After the fight, awake and with the squad still there: the new number.</summary>
    void Reckon(World world, Rival r, CharacterCold cold)
    {
        if (r.Reckon == Reckoning.None) return;
        if (!r.Counting || r.Away || r.Phase != Phase.Recovering || LwMod.Settings.Talk <= 0) { r.Reckon = Reckoning.None; return; }
        if (cold is not { InCombat: false, IsImprisoned: false, Medical: { Dead: false, Incapacitated: false } } || Sleep.Is(world, r.Id) || Speech.Speaking(world, r.Id) ||
            Speech.Wordless(world, r.Id) || !world.Characters.TryResolveNext(r.Id, out int me)) return;
        var at = world.Characters.Next[me].Position;
        if (NearestOfTheSquad(world, at, Earshot) is null) return;
        ulong roll = (ulong)Spread(r.Name + ":reckon", r.Returns + r.Wins, 100);
        var tally = TallyOf(r);
        string line = r.Reckon == Reckoning.Won ? TallyRules.Won(tally, roll) : TallyRules.Beaten(tally, r.Reckon == Reckoning.Limb, roll);
        r.Reckon = Reckoning.None;
        Reckons(world, r, line);
        if (Known(world, r, at) is { IsNone: false } mate && LwDeeds.For(world) is { Reply: null } deeds)
            deeds.Reply = (mate, TallyRules.Answer(roll / 3), world.Tick + (long)(SquadTales.ReplySeconds / world.TickSeconds));
    }

    static void Reckons(World world, Rival r, string line)
    {
        Speech.Say(world, r.Id, line);
        LogTally.Add("lines from the rival who keeps count");
        LwMod.Log($"rivals: {r.Name}: \"{line}\"");
    }

    // ---- save ----

    const int TallyTag = 0x4C524354;   // "LRCT"

    /// <summary>What's known without any of this saved: the limb that made them a rival.</summary>
    static (int Arms, int Legs) FromGrudge(Rival r) =>
        (r.Grudge.StartsWith("lost an arm", StringComparison.Ordinal) ? 1 : 0, r.Grudge.StartsWith("lost a leg", StringComparison.Ordinal) ? 1 : 0);

    static bool HasTally(Rival r) => (r.ArmsLost, r.LegsLost) != FromGrudge(r) || r.FriendsLost != 0 || r.Counting;

    void WriteTally(BinaryWriter w)
    {
        if (!rivals.Any(HasTally)) return;
        w.Write(TallyTag);
        foreach (var r in rivals) { w.Write(r.ArmsLost); w.Write(r.LegsLost); w.Write(r.FriendsLost); w.Write(r.Counting); }
    }

    void ReadTally(BinaryReader rd)
    {
        dead.Clear();
        stumpsBefore.Clear();
        shouts.Clear();
        if (!ReadTag(rd, TallyTag, rivals.Count * 13))
        {
            foreach (var r in rivals) (r.ArmsLost, r.LegsLost) = FromGrudge(r);        // nothing more to tell, or saved before anybody counted
            return;
        }
        foreach (var r in rivals) (r.ArmsLost, r.LegsLost, r.FriendsLost, r.Counting) = (rd.ReadInt32(), rd.ReadInt32(), rd.ReadInt32(), rd.ReadBoolean());
    }

    void HashTally(ref StateHasher h)
    {
        foreach (var r in rivals)
        {
            if (!HasTally(r)) continue;
            h.Add(r.ArmsLost); h.Add(r.LegsLost); h.Add(r.FriendsLost); h.Add(r.Counting ? 1 : 0);
        }
    }
}

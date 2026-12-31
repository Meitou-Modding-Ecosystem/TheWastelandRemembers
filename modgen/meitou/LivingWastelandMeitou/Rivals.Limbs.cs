// What a lost limb costs a rival for good (roadmap 2.222; Jame and Alcomancer on Discord, and the user, 2026-12-30). A new limb was free at every
// return: a starving bandit had one a week, and the Holy Nation, who attack people with robot limbs, wore them. Now:
// - the poor get a scrap leg once for each leg, and no arms; the middling each limb once; the wealthy whatever they need; the Holy Nation none;
// - one leg short means crawling, in the game. Nobody comes on their belly: they send friends instead, or give it up;
// - except the Holy Nation, who have a friend carry them: he shouts, the others fight, and the one holding him runs when they lose;
// - with neither arm they come along behind friends, curse the squad, and run when the friends are beaten;
// - without the right arm the game lets nobody hold a weapon, so they learn to fight with their feet; without the left a two-handed weapon is
//   swapped for one that takes one hand. What they were good at comes along to the new way of fighting.
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    const float ShoulderOff = 450, StandOff = 300, CurseFrom = 600, WaitOff = 1700;            // 45, 30, 60 and 170 m
    const string OneHander = "65260-rebirth.mod";           // Short-Cleaver, for one whose own kind carries nothing for one hand

    /// <summary>Whether the game lets somebody crawling be picked up (Meitou 0.28; before, only somebody out cold).</summary>
    static readonly bool LiftsTheAwake = typeof(World).Assembly.GetName().Version >= new Version(0, 28);

    static List<int> Stumps(CharacterCold c) => c.Medical is not { } med ? [] :
        [.. med.Parts.Where(p => p.Limb == LimbState.Stump && p.Replacement is null && p.Template.Type is BodyPartType.Arm or BodyPartType.Leg && p.Template.LimbSlot is >= 0 and < 4)
            .Select(p => p.Template.LimbSlot).Distinct()];

    /// <summary>What state they'd set out in, once fitted with what they can still get.</summary>
    ProstheticRules.Able AbleToCome(Rival r, CharacterCold c)
    {
        string? faction = FactionOf(c);
        return ProstheticRules.AbleWith(Stumps(c).Where(s => ProstheticRules.Limb(ProstheticRules.Of(faction), s, faction, r.LimbsHad) is null));
    }

    /// <summary>About to set out: what they're fit for. False for one who gives it up instead.</summary>
    bool SetsOutFit(World world, Rival r, CharacterCold c, Platoon? party)
    {
        StartCounting(world, r, c);
        (r.Able, r.Friends, r.Cursed) = (AbleToCome(r, c), null, false);
        if (r.Able == ProstheticRules.Able.Fights) return true;
        // an older client only lets somebody out cold be picked up; there they stay home like anybody else
        if (r.Able == ProstheticRules.Able.NoLegs && ProstheticRules.Refuses(FactionOf(c)) && LiftsTheAwake && c.Race is not { Carriable: false }) r.Able = ProstheticRules.Able.Carried;
        r.Hired = r.Hired && BandAbout(world, r);                           // found out on the road, with a band sent for already
        (r.Shouted, r.ShoutAt) = (0, 0);
        Relieve(world, r);
        MakeUpTheirMind(world, r);
        return CallsOnFriends(world, r, c, party);
    }

    /// <summary>About to set out with nothing known of the shape they're in: as anybody would, till they are seen. What the last hunt was like no longer
    /// counts: after a load its beaten friends were "sent" again and told as beaten in the same breath (review 2026-12-31).</summary>
    void SetsOutUnseen(World world, Rival r)
    {
        if (r.Friends is not null) r.Hired = false;
        (r.Able, r.Friends, r.Cursed) = (ProstheticRules.Able.Fights, null, false);
        (r.Shouted, r.ShoutAt) = (0, 0);
        Relieve(world, r);
    }

    static bool BandAbout(World world, Rival r) => world.Platoons.All.Any(p => !p.Dead && Pursuit.ReadTag(p) == HiredTag(r));

    /// <summary>Whether one who can't fight sends friends (the stubborn always, the rest once and not all of them), or gives it up. Settles it.</summary>
    bool CallsOnFriends(World world, Rival r, CharacterCold c, Platoon? party)
    {
        bool friends = r.Mind != Mind.Grateful && ProstheticRules.SendsFriends(r.FriendsBeaten, r.Counting ? 0 : Spread(r.Name + ":nature", 0, 100), Spread(r.Name + ":friends", r.Returns, 100)) &&
            (r.Friends = FriendsSquad(world, c, party, r.Name)) is not null;
        if (friends) return true;
        r.Quit = Quit.Due;
        LwMod.Log($"rivals: {r.Name} can't fight any more ({r.Able}) and gives it up");
        return false;
    }

    /// <summary>A squad of their own people to call on: what roams the land under their flag, else more of what they came with. Not one TWR adds: those
    /// are somebody in particular (on the bench, 2026-12-30: a rival's friends were an outlaw's band).</summary>
    string? FriendsSquad(World world, CharacterCold c, Platoon? party, string who)
    {
        if (data is null || c.Faction < 0 || c.Faction >= data.Factions.Count) return null;
        bool Theirs(string id) => !id.EndsWith("-LivingWasteland.mod", StringComparison.OrdinalIgnoreCase) && data.Db.Find(id) is { } record && SquadTemplate.From(record).Faction is { } f && data.FactionIndex(f) == c.Faction;
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (data.Biomes is { } land)
            foreach (var group in land.Groups)
                foreach (var squad in group.HomelessSpawns)
                    if (squad.V0 > 0 && Theirs(squad.Id)) found[squad.Id] = found.GetValueOrDefault(squad.Id) + squad.V0;
        // fighters: an army's patrol where they have one, and nobody with goods or captives to see to
        SquadTemplate Of(string id) => SquadTemplate.From(data.Db.Find(id)!);
        var free = found.Where(f => Of(f.Key) is { IsTrader: false } t && t.Vendors.Count + t.Slaves.Count + t.Prisoners.Count == 0).ToList();
        var patrols = free.Where(f => Of(f.Key) is { RoamingMilitary: true, AiPackages.Count: < 2 }).ToList();
        return ExileRules.Pick([.. (patrols.Count > 0 ? patrols : free).Select(f => (f.Key, f.Value))], (ulong)SquadRecord.StableHash($"{world.Seed}:{who}:friends"))
            ?? (party?.TemplateId is { Length: > 0 } own && Theirs(own) ? own : null);
    }

    /// <summary>Their friends are beaten, or never made it: the hunt is over, and most have nobody left to ask.</summary>
    void FriendsLost(World world, Rival r)
    {
        var how = r.Able;
        r.FriendsBeaten++;
        r.Returns++;
        BeginRecovery(r, world.GameHours + 48 + Spread(r.Name, r.Returns, 48));
        LetGo(world, r);
        r.Escaping = ProstheticRules.Watches(how);
        bool held = how == ProstheticRules.Able.Carried && Held(world, r) is not null;
        if (held) Shout(world, r, RivalStoryRules.CarriedOff((ulong)Spread(r.Name + ":off", r.Returns, 100)));
        LwMod.Log($"rivals: {r.Name}'s friends are beaten ({r.FriendsBeaten})");
        Tell(world, held ? $"{r.Name}'s friends are beaten, and the one holding {r.Name} ran for it." : how == ProstheticRules.Able.Carried ? $"{r.Name}'s friends are beaten, and nobody's left to carry {r.Name}." : how == ProstheticRules.Able.NoArms ? $"{r.Name}'s friends are beaten, and {r.Name} ran for it." : $"The friends {r.Name} sent are beaten.",
            held ? $"{r.Name} was carried into a fight, watched friends lose it, and was carried off again." : how == ProstheticRules.Able.Carried ? $"{r.Name} was carried into a fight and left on the ground." : how == ProstheticRules.Able.NoArms ? $"{r.Name} brought friends, watched them lose, and ran." : $"{r.Name} sent friends after the squad. They lost.", 55, new Vector3(r.X, 0, r.Z));
    }

    /// <summary>With neither arm they keep 30 m off and curse the squad, while the others do the work.</summary>
    void HangBack(World world, Rival r)
    {
        keptBack.Add(r.Slot);
        KeepOff(world, r, pass: true);
    }

    readonly HashSet<int> keptBack = [];

    /// <summary>Between passes too: on the bench (2026-12-30) the one doing the carrying had strolled into the fight by the next.</summary>
    void KeepBack(World world)
    {
        foreach (var r in rivals)
        {
            if (bearers.ContainsKey(r.Slot) && !(r.Holds && r.Able == ProstheticRules.Able.Carried)) Relieve(world, r);      // dead, jailed, settled: nobody left to hold
            // only those the last pass kept back: with the squad in a town they wait outside it with the rest (review 2026-12-31)
            else if (r.Phase == Phase.Hunting && keptBack.Contains(r.Slot)) KeepOff(world, r, pass: false);
        }
    }

    void KeepOff(World world, Rival r, bool pass)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(r.Id, out int me) || table.Cold(me) is not { Medical: { Incapacitated: false } } cold || Pursuit.Captive(cold) && HeldBy(world, r) is null) return;
        int feet = me;
        if (r.Able == ProstheticRules.Able.Carried)
        {
            if (Held(world, r) is { } by) feet = by;
            else { if (pass) PickedUp(world, r, me, cold); return; }                  // nobody comes on their belly
        }
        var at = table.Next[me].Position;
        if (NearestOfTheSquad(world, at, 4000) is not { } mate) return;
        var (_, there, near) = mate;
        // on the bench (2026-12-30) one stood 30 m from the squad on his own, with the friends still 200 m behind him
        float off = FriendsAbout(world, r, cold, there) ? r.Able == ProstheticRules.Able.Carried ? ShoulderOff : StandOff : WaitOff;
        if (near < CurseFrom && off < WaitOff && !r.Cursed && !Speech.Wordless(world, r.Id) && LwMod.Settings.Talk > 0)
        {
            r.Cursed = true;
            string line = CountGreeting(r) ?? RivalStoryRules.Curse(EnglishNames.Faction(FactionOf(cold)), (ulong)Spread(r.Name + ":curse", r.Returns, 100));
            Speech.Say(world, r.Id, line);
            LwMod.Log($"rivals: {r.Name}: \"{line}\"");
        }
        else if (r.Able == ProstheticRules.Able.Carried && r.Cursed && off < WaitOff && near < CurseFrom && r.Shouted < RivalStoryRules.ShoulderLines && world.GameHours >= r.ShoutAt)
        {
            if (r.ShoutAt > 0) Shout(world, r, RivalStoryRules.Shoulder((ulong)Spread(r.Name + ":shoulder", 0, 100) + (ulong)(r.Returns * RivalStoryRules.ShoulderLines), r.Shouted++));
            r.ShoutAt = world.GameHours + 0.2;                              // about every half a minute at normal speed
        }
        if (cold.InCombat && near >= off) return;                          // running from it already, or somebody else's fight
        var flat = new Vector2(at.X - there.X, at.Z - there.Z);
        float gap = flat.Length();
        if (gap > off * 0.8f && gap < off * 1.4f) 
        {
            if (table.Cold(feet) is { InCombat: false } && TaskStart.OnAiWalk(table, feet)) TaskStart.Become(world, feet, CharacterTask.Idle, TaskType.Idle, TaskSource.Order);
            return;
        }
        var spot = new Vector2(there.X, there.Z) + (gap > 1 ? flat / gap : Vector2.UnitX) * off;
        if (feet != me && table.Cold(feet)!.InCombat) world.Defer(new StopCommand([table.IdOf(feet)]) { Tick = world.Tick + 1 });
        if (Vector2.Distance(table.Next[feet].Goal, spot) > 60 || table.Cold(feet)!.InCombat) TaskStart.Walk(world, feet, spot, gap < off ? (byte)1 : (byte)0, TaskType.TravelToTargetPackage, TaskSource.Order);
    }

    // Who carries whom, by rival. Not saved: whoever holds them after a load is found again, or somebody picks them up again.
    readonly Dictionary<int, CharacterId> bearers = [], ledBy = [];

    CharacterId? BearerOf(Rival r) => r.Able == ProstheticRules.Able.Carried && bearers.TryGetValue(r.Slot, out var by) ? by : null;

    /// <summary>Who holds them, if it's one of their own.</summary>
    static int? HeldBy(World world, Rival r)
    {
        var table = world.Characters;
        return table.TryResolveNext(r.Id, out int me) && table.Cold(me) is { CarriedBy.IsNone: false } cold && table.TryResolveNext(cold.CarriedBy, out int by) &&
            table.Cold(by) is { IsPlayer: false } c && c.Faction == cold.Faction ? by : null;
    }

    /// <summary>The same for one who is carried to the fight, and whoever holds them is kept out of it. Not for a rival who can fight and whom a mate picks
    /// up off the ground: that mate never fought again (review 2026-12-31).</summary>
    int? Held(World world, Rival r)
    {
        if (HeldBy(world, r) is not { } by || r.Able != ProstheticRules.Able.Carried) return null;
        var table = world.Characters;
        var c = table.Cold(by)!;
        bearers[r.Slot] = table.IdOf(by);
        c.Orders |= CharacterOrders.Passive;
        // the rest of a squad follow their leader: after a load the one carrying followed his into the fight, Vance and all (bench, 2026-12-30)
        if (world.Squads.Find(c.SquadId) is { } own && own.Leader != bearers[r.Slot]) { ledBy.TryAdd(r.Slot, own.Leader); own.Leader = bearers[r.Slot]; }
        return by;
    }

    /// <summary>Whoever carried them has their hands free, and fights like the rest again.</summary>
    void Relieve(World world, Rival r)
    {
        ledBy.Remove(r.Slot, out var before);
        if (!bearers.Remove(r.Slot, out var by) || !world.Characters.TryResolveNext(by, out int s)) return;
        world.Characters.Cold(s)!.Orders &= ~CharacterOrders.Passive;
        if (world.Squads.Find(world.Characters.Cold(s)!.SquadId) is { } own && own.Leader == by && own.Members.Contains(before)) own.Leader = before;
    }

    /// <summary>One of the friends is told to pick them up: the one told already if they still can, else the nearest with nothing better to do, as long
    /// as somebody is left to do the fighting. Told again each pass until they have.</summary>
    void PickedUp(World world, Rival r, int me, CharacterCold cold)
    {
        var table = world.Characters;
        if (r.ShoutAt > 0)                                                  // was up there, and shouting
        {
            r.ShoutAt = 0;
            Shout(world, r, RivalStoryRules.Dropped((ulong)Spread(r.Name + ":dropped", r.Returns, 100)));
        }
        if (!cold.CarriedBy.IsNone || !CarrySystem.CanBeLifted(cold)) return;   // the squad has them
        var bands = world.Platoons.All.Where(p => !p.Dead && p.State == PlatoonState.Loaded && Pursuit.ReadTag(p) == HiredTag(r)).Select(p => p.SquadId).ToHashSet();
        var able = Enumerable.Range(0, table.HighWater).Where(s => s != me && table.Next[s].Alive && table.Cold(s) is { Medical: { Incapacitated: false, Maimed: false } } c &&
            bands.Contains(c.SquadId) && !Pursuit.Captive(c)).ToList();
        if (able.Count < 2) { Relieve(world, r); return; }
        var free = able.Where(s => CarrySystem.CanCarry(world, table.Cold(s)!)).ToList();
        if (free.Count == 0) return;
        int who = bearers.TryGetValue(r.Slot, out var told) && table.TryResolveNext(told, out int t) && free.Contains(t) ? t
            : free.MinBy(s => Vector3.DistanceSquared(table.Next[s].Position, table.Next[me].Position));
        var id = table.IdOf(who);
        if (!bearers.TryGetValue(r.Slot, out var was) || was != id) LwMod.Log($"rivals: {table.Cold(who)!.Name} goes to pick {r.Name} up");
        if (was != id) Relieve(world, r);
        bearers[r.Slot] = id;
        table.Cold(who)!.Orders |= CharacterOrders.Passive;                 // the others do the fighting
        world.Defer(new PickUpOrder([id], r.Id) { Tick = world.Tick + 1 });
    }

    /// <summary>The one holding them runs for it, away from the squad.</summary>
    void CarriedAway(World world, Rival r, int by, List<(float X, float Z)> players)
    {
        var at = world.Characters.Next[by].Position;
        var near = Pursuit.Nearest(players, at.X, at.Z);
        var off = new Vector2(at.X - near.X, at.Z - near.Z);
        if (off.Length() < WalkOffRadius * 2)
        {
            var way = off.LengthSquared() > 1 ? Vector2.Normalize(off) : Vector2.UnitX;
            Span<float> turns = [0, 0.5f, -0.5f, 1f, -1f];
            foreach (float turn in turns)
            {
                var to = new Vector2(at.X, at.Z) + Vector2.Transform(way, Matrix3x2.CreateRotation(turn)) * WalkOffRadius;
                if (!Pursuit.Walkable(world, to.X, to.Y)) continue;
                if (Vector2.Distance(world.Characters.Next[by].Goal, to) > 300) TaskStart.Walk(world, by, to, 1, TaskType.TravelToTargetPackage, TaskSource.Order);
                break;
            }
        }
        TellHeld(world, r);
    }

    static void Shout(World world, Rival r, string line)
    {
        if (LwMod.Settings.Talk <= 0 || Speech.Wordless(world, r.Id)) return;
        Speech.Say(world, r.Id, line);
        LwMod.Log($"rivals: {r.Name}: \"{line}\"");
    }

    /// <summary>Whether any who'll do the fighting are up with the squad already, or nearly.</summary>
    static bool FriendsAbout(World world, Rival r, CharacterCold self, Vector3 squad)
    {
        var bands = world.Platoons.All.Where(p => !p.Dead && p.State == PlatoonState.Loaded && Pursuit.ReadTag(p) == HiredTag(r)).Select(p => p.SquadId).Append(self.SquadId).ToHashSet();
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
            if (table.Next[s].Alive && table.Cold(s) is { Medical: { Incapacitated: false, Maimed: false } } c && !ReferenceEquals(c, self) && bands.Contains(c.SquadId) &&
                Vector3.Distance(table.Next[s].Position, squad) < CurseFrom) return true;
        return false;
    }

    /// <summary>Another rival, or somebody there is only one of.</summary>
    bool SomebodyKnown(CharacterCold c) => rivals.Any(o => o.Holds && MatchesRoster(o, c)) || data?.Db.Find(c.RecordId)?.GetBool("unique") == true;

    /// <summary>Those of their band with no arms, or a leg gone, stay home (Jame: one kept turning up and running off). Only while the band is off screen.</summary>
    void LeaveTheMaimed(Rival r, Platoon party)
    {
        if (party is not { State: PlatoonState.Unloaded, Stored: { } stored }) return;
        int left = stored.Members.RemoveAll(m => !m.Leader && !MatchesRoster(r, m.Cold) && m.Cold.Medical?.Maimed == true &&
            !Pursuit.Captive(m.Cold) && !SomebodyKnown(m.Cold));            // another rival in the band was gone for good (review 2026-12-31)
        if (left > 0) LwMod.Log($"rivals: {left} of {r.Name}'s people can't fight any more and stay home");
    }

    /// <summary>Fits their weapon and their skill to the arms they've left. Once for each loss: what was made up for is kept (Arms, Stride).</summary>
    void Relearn(Rival r, CharacterCold c)
    {
        if (c.Medical is not { } med || c.Stats is not { } st) return;
        bool left = med.ArmWorks(left: true), right = med.ArmWorks(left: false);
        var best = Skilled(c);
        if (!right) st[StatsEnumerated.MartialArts] = Math.Max(st[StatsEnumerated.MartialArts], st[best]);
        else if (!left) TakeOneHander(r, c, best);

        float arms = left && right ? 1 : ProstheticRules.ArmCost, stride = 1;
        foreach (var p in med.Parts)
            if (p.Template.Type == BodyPartType.Leg && p.Replacement is { } leg) stride *= leg.Multiplier(StatsEnumerated.Athletics, p.ReplacementQuality);
        foreach (var k in new[] { StatsEnumerated.MeleeAttack, StatsEnumerated.MeleeDefence, StatsEnumerated.Strength, StatsEnumerated.Dexterity, StatsEnumerated.MartialArts })
            st[k] = ProstheticRules.MadeUp(st[k], r.Arms, arms, 95);
        st[StatsEnumerated.Athletics] = ProstheticRules.MadeUp(st[StatsEnumerated.Athletics], r.Stride, stride, 80);
        if (arms != r.Arms || stride != r.Stride)
            LwMod.Log(FormattableString.Invariant($"rivals: {r.Name} has got used to it (arms {r.Arms:0.00} to {arms:0.00}, legs {r.Stride:0.00} to {stride:0.00}): attack {st[StatsEnumerated.MeleeAttack]:0}, athletics {st[StatsEnumerated.Athletics]:0}"));
        (r.Arms, r.Stride) = (arms, stride);
    }

    static StatsEnumerated Skilled(CharacterCold c)
    {
        var all = new[] { StatsEnumerated.Katanas, StatsEnumerated.Sabres, StatsEnumerated.Blunt, StatsEnumerated.HeavyWeapons, StatsEnumerated.Hackers, StatsEnumerated.Polearms };
        return all.MaxBy(k => c.Stats![k]);
    }

    static StatsEnumerated SkillOf(int category) => category switch
    {
        0 => StatsEnumerated.Katanas, 1 => StatsEnumerated.Sabres, 2 => StatsEnumerated.Blunt, 3 => StatsEnumerated.HeavyWeapons,
        8 => StatsEnumerated.Polearms, _ => StatsEnumerated.Hackers,
    };

    void TakeOneHander(Rival r, CharacterCold c, StatsEnumerated best)
    {
        if (data is null || c.Inventory is not { } kit) return;
        int Category(string id) => data.Db.Find(id)?.GetInt("skill category") ?? 0;
        var held = kit.Items.Where(i => i.Type is FcsRecordType.Weapon or FcsRecordType.Crossbow && i.Section is "back" or "hip").ToList();
        if (held.Count == 0 || held.Any(i => i.Type == FcsRecordType.Weapon && !ProstheticRules.TwoHanded(Category(i.Record)))) return;
        string pick = data.Db.Find(c.RecordId)?.GetReferences("weapons").Where(w => w.Values.Value0 > 0 && data.Db.Find(w.TargetStringId) is { Type: FcsRecordType.Weapon })
            .Select(w => w.TargetStringId).FirstOrDefault(id => !ProstheticRules.TwoHanded(Category(id))) ?? OneHander;
        int quality = Quality(r, c);
        if (data.Items.Create(pick, 1, quality) is not { Type: FcsRecordType.Weapon } weapon) return;
        weapon.Level = quality;
        foreach (var old in held) kit.Remove(old);
        if (!Wear(kit, weapon, c)) { foreach (var old in held) kit.Items.Add(old); return; }
        Refresh(c);
        var skill = SkillOf(Category(pick));
        c.Stats![skill] = Math.Max(c.Stats[skill], c.Stats[best]);
        LwMod.Log($"rivals: {r.Name} has one arm to fight with: {held[0].Name} for {weapon.Name}");
    }

    // ---- save ----

    const int LimbsTag = 0x4C524C4D;   // "LRLM"

    static bool HasLimbState(Rival r) => r.LimbsHad != 0 || r.Arms != 1 || r.Stride != 1 || r.Able != ProstheticRules.Able.Fights || r.FriendsBeaten > 0 || r.Friends is not null;

    void WriteLimbs(BinaryWriter w)
    {
        if (!rivals.Any(HasLimbState)) return;
        w.Write(LimbsTag);
        foreach (var r in rivals)
        {
            w.Write(r.LimbsHad); w.Write(r.Arms); w.Write(r.Stride); w.Write((byte)r.Able); w.Write(r.FriendsBeaten); w.Write(r.Friends ?? ""); w.Write(r.Hired); w.Write(r.Cursed);
        }
    }

    void ReadLimbs(BinaryReader rd)
    {
        if (!ReadTag(rd, LimbsTag, rivals.Count * 17)) return;
        foreach (var r in rivals)
        {
            (r.LimbsHad, r.Arms, r.Stride, r.Able, r.FriendsBeaten) = (rd.ReadByte(), rd.ReadSingle(), rd.ReadSingle(), (ProstheticRules.Able)rd.ReadByte(), rd.ReadInt32());
            r.Friends = rd.ReadString() is { Length: > 0 } squad ? squad : null;
            (r.Hired, r.Cursed) = (rd.ReadBoolean(), rd.ReadBoolean());
        }
    }

    void HashLimbs(ref StateHasher h)
    {
        foreach (var r in rivals)
        {
            if (!HasLimbState(r)) continue;
            h.Add((int)r.LimbsHad); h.Add(BitConverter.SingleToInt32Bits(r.Arms)); h.Add(BitConverter.SingleToInt32Bits(r.Stride));
            h.Add((int)r.Able); h.Add(r.FriendsBeaten); h.Add(SquadRecord.StableHash(r.Friends ?? "")); h.Add(r.Hired ? 1 : 0);
        }
    }
}

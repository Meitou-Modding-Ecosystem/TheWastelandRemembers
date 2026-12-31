using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Roadmap 2.199: a rival takes their own severed limb along and is looted of it, and whoever fought them sees them coming.</summary>
[Collection("settings")]
public sealed class RivalStoryWorldTests
{
    static readonly Vector3 Ground = new(0, 150, 0);

    sealed class Fight : IDisposable
    {
        readonly int talk = LwMod.Settings.Talk, keepers = RivalsSystem.Keepers;
        readonly Action<string> log = LwMod.Log;
        public readonly List<string> Log = [];
        public readonly PopulationData Data;
        public readonly RivalsSystem Rivals;
        public readonly SimWorld World;
        public readonly Squad? Band;
        public readonly CharacterId Leaf, Hollin, Bram;
        public readonly Inventory LeafBag = new(20, 20), HollinBag = new(20, 20);

        /// <param name="truces">With a dialogue system and a squad of their own, so a truce can be made.</param>
        public Fight(bool drop = true, bool ownStump = true, bool keeps = true, bool truces = false, bool downed = false, bool dying = false)
        {
            LwMod.Settings.Talk = 100;
            RivalsSystem.Keepers = keeps ? 100 : 0;
            LwMod.Log = Log.Add;
            var limb = W.Rec("severed-left-arm", FcsRecordType.Item, "Severed Left Arm");
            Data = W.Data([limb, W.Rec("r-Hollin", FcsRecordType.Character, "Hollin")]);
            Rivals = new(Data);
            var deeds = new LwDeedsSystem([], Data);
            var words = truces ? new DialogueSystem(Data) : null;
            World = truces ? W.World(new LwSystem(null, words, Data), words!, deeds, Rivals) : W.World(deeds, Rivals);
            if (truces) World.Squads.Add(Band = new Squad { Id = World.Squads.NextId(), TemplateId = "band", Faction = W.Bandits });
            Leaf = W.Spawn(World, "Leaf", W.Player, Ground, LeafBag);
            Bram = W.Spawn(World, "Bram", W.Player, Ground + Vector3.UnitZ * 40);
            Hollin = W.Spawn(World, "Hollin", W.Bandits, Ground + Vector3.UnitX * 100, HollinBag, squad: Band?.Id ?? -1);
            Band?.Members.Add(Hollin);
            Cold.Race = new RaceData { SeveredLimbs = [new SlotReference(0, limb.StringId)] };
            var chest = new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100) { Flesh = 90 };
            var arm = new HealthPart(new BodyPartTemplate { StringId = "arm", Name = "Arm", Type = BodyPartType.Arm }, 1, 100) { Limb = LimbState.Stump };
            Cold.Medical = new MedicalState([chest, arm]) { Blood = 95 };
            World.RunTicks(2);
            if (drop) Drop(limb.StringId, ownStump ? Hollin : Bram);
            var record = LwDeeds.For(World)!.Record;
            record.FightLook(["Leaf"], []);
            var hit = W.Hit(World, Leaf, Hollin) with { Part = 1 };
            if (downed) Out(Cold, true);
            if (dying) chest.Flesh = -40;
            Rivals.Hit(World, hit, Cold, World.Characters.Cold(Leaf.Slot), "Leaf", false);
            Rivals.FightEnded(World, won: true);
            Out(Cold, false);
        }

        void Drop(string item, CharacterId from)
        {
            var drop = typeof(GroundItems).GetMethods().Single(m => m.Name == "Drop");
            var source = Nullable.GetUnderlyingType(drop.GetParameters()[3].ParameterType)!;
            var ctor = source.GetConstructors().Single(c => c.GetParameters().Length >= 3);
            object?[] args = [from, "Bip01 L UpperArm", World.Tick, Vector3.Zero];
            drop.Invoke(World.GroundItems, [Data.Items.Create(item)!, Ground + Vector3.UnitX * 95, 0f, ctor.Invoke(args[..ctor.GetParameters().Length])]);
        }

        public CharacterCold Cold => World.Characters.Cold(Hollin.Slot)!;
        public RivalsSystem.Rival Rival => Assert.Single(Rivals.All);
        public ItemInstance? Limb(Inventory bag) => bag.All().SingleOrDefault(i => i.Record == "severed-left-arm");
        public void Move(CharacterId who, Vector3 to)
        {
            System.Runtime.CompilerServices.Unsafe.AsRef(in World.Characters.Previous[who.Slot]).Position = to;
            World.Characters.Next[who.Slot].Position = to;
        }
        public void Pass() => World.RunTicks(301);
        public void SquadLeaves() { Move(Leaf, Ground + Vector3.UnitZ * 3000); Move(Bram, Ground + Vector3.UnitZ * 3000); World.GameHours += 3; Pass(); Assert.True(Rival.Told, string.Join("\n", Log)); }
        public void Hunt() { World.GameHours = Rival.Next + 0.1; Pass(); Assert.True(Rival.Phase == RivalsSystem.Phase.Hunting, string.Join("\n", Log)); }
        public void Loot() { var limb = Limb(HollinBag)!; HollinBag.Remove(limb); LeafBag.Add(limb); }
        public string Said(CharacterId who)
        {
            var up = (IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(World)!;
            return up.Contains(who) ? up[who]!.ToString()! : "";
        }
        public void Reload()
        {
            using var save = new MemoryStream();
            Rivals.Write(save);
            save.Position = 0;
            Rivals.Read(save);
        }
        public void Dispose() { World.Dispose(); (LwMod.Settings.Talk, LwMod.Log, RivalsSystem.Keepers) = (talk, log, keepers); }
    }

    static void Out(CharacterCold who, bool cold) => typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(who.Medical, cold);
    static void Need() { if (!RivalsSystem.KeepsLimbs) throw new SkipException("can't run here: Meitou doesn't say whose limb it is"); }
    static bool Any(Func<ulong, string> line, string said) => Enumerable.Range(0, 60).Any(r => said.Contains(line((ulong)r)));

    [SkippableFact]
    public void A_rival_takes_their_arm_along_and_carries_it_to_the_next_meeting()
    {
        Need();
        using var fight = new Fight();
        var lying = Assert.Single(fight.World.GroundItems.All);
        var mark = LimbMark.Read(ItemUses.Tag(lying.Item))!;
        Assert.Equal((0, "Leaf", false), (mark.Slot, mark.By, mark.Kept));
        Assert.EndsWith("'s left arm", lying.Item.Name);
        fight.Pass();
        Assert.Single(fight.World.GroundItems.All);                      // the squad is still there: nothing vanishes before their eyes
        fight.Reload();
        fight.SquadLeaves();
        Assert.True(fight.Rival.Told);
        Assert.Empty(fight.World.GroundItems.All);
        Assert.Null(fight.Limb(fight.HollinBag));
        fight.Reload();
        fight.Hunt();
        var arm = fight.Limb(fight.HollinBag)!;
        Assert.EndsWith("'s left arm", arm.Name);
        KeepsakeBook.SetName(arm, "Severed Left Arm");                  // as a save gives it back
        fight.Reload();
        fight.World.RunTicks(2);
        Assert.EndsWith("'s left arm", arm.Name);
        var rows = PanelLines.ForItem(arm.Record, arm.Name, ItemUses.Tag(arm))!;
        Assert.Contains(" lost it to Leaf", rows[0].Label);
        Assert.Equal("They kept it.", rows[1].Label);
    }

    [SkippableFact]
    public void One_the_squad_picked_up_first_is_the_squads()
    {
        Need();
        using var fight = new Fight();
        var lying = fight.World.GroundItems.All[0];
        fight.World.GroundItems.Take(lying.Id);
        fight.LeafBag.Add(lying.Item);
        fight.SquadLeaves();
        fight.Hunt();
        Assert.Null(fight.Limb(fight.HollinBag));
        Assert.Equal(LimbStory.Looted, fight.Rival.Limb);
        var held = fight.Limb(fight.LeafBag)!;
        Assert.Single(PanelLines.ForItem(held.Record, held.Name, ItemUses.Tag(held))!);     // whose and when, and no "They kept it."
    }

    /// <summary>Two in three leave it lying (the user, 2026-12-28), and ask after it when the squad carries it about.</summary>
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_who_leaves_it_lying_still_asks_if_the_squad_has_it(bool picked)
    {
        Need();
        using var fight = new Fight(keeps: false);
        fight.SquadLeaves();
        var lying = Assert.Single(fight.World.GroundItems.All);
        fight.Reload();
        if (picked) { fight.World.GroundItems.Take(lying.Id); fight.LeafBag.Add(lying.Item); }
        fight.Pass();
        Assert.Equal(LimbStory.Lying, fight.Rival.Limb);                 // nothing to say before they next meet
        fight.Hunt();
        Assert.Null(fight.Limb(fight.HollinBag));
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 400);
        fight.Pass();
        Assert.Equal(picked, Any(r => RivalStoryRules.Meeting(true, r), fight.Said(fight.Hollin)));
    }

    // ---- being let live ----

    static void Mercy() => Skip.IfNot(Truces.Available && LastingActors.Available, "this Meitou can't take a truce back");

    [SkippableTheory]
    [InlineData(false, false, "Left")]
    [InlineData(true, false, "Left")]
    [InlineData(true, true, "Bandaged")]
    public void Being_let_live_is_kept_with_them(bool bandage, bool downed, string let)
    {
        using var fight = new Fight(drop: false, downed: true);
        if (bandage) fight.Rivals.Bandaged(fight.World, downed ? fight.Hollin : fight.Bram, "Leaf");
        fight.Reload();
        Assert.Equal(let, fight.Rival.Let.ToString());
        if (!bandage) return;
        fight.Pass();                                                    // found again after the load
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Leaf, fight.Hollin), fight.Cold, fight.World.Characters.Cold(fight.Leaf.Slot), "Leaf", false);
        Assert.Equal(LetBe.Left, fight.Rival.Let);                       // patched up, then hit again
    }

    // Jame, 2026-12-29: bandaged and then turned in is no reason to be grateful
    [SkippableTheory]
    [InlineData(true, "None")]
    [InlineData(false, "Bandaged")]
    public void Turned_in_after_the_bandages_they_have_nothing_to_thank_the_squad_for(bool turnedIn, string let)
    {
        using var fight = new Fight(drop: false, downed: true);
        fight.Rivals.Bandaged(fight.World, fight.Hollin, "Leaf");
        fight.Pass();
        BountyReceipts.Paid(fight.World, fight.Leaf, fight.Hollin, W.Bandits, turnedIn ? 1000 : 0);
        fight.Rivals.Bandaged(fight.World, fight.Hollin, "Leaf");         // seen to again in the cage
        fight.Reload();
        Assert.Equal(let, fight.Rival.Let.ToString());
    }

    [SkippableTheory]
    [InlineData(1, true)]
    [InlineData(20, false)]                                              // bandaged half a day later: not over this fight
    public void One_whose_life_the_squad_saves_comes_back_for_it(double hours, bool rival)
    {
        using var fight = new Fight(drop: false, downed: true, dying: true);
        Assert.Empty(fight.Rivals.All);                                  // nobody makes a rival of the dying
        fight.World.GameHours += hours;
        var chest = fight.Cold.Medical!.Parts[0];
        chest.Bandage = 20;
        fight.Rivals.Bandaged(fight.World, fight.Hollin, "Leaf");
        Assert.Empty(fight.Rivals.All);                                  // still in danger
        chest.Bandage = 60;
        fight.Rivals.Bandaged(fight.World, fight.Hollin, "Leaf");
        if (!rival) { Assert.Empty(fight.Rivals.All); return; }
        Assert.Equal(LetBe.Bandaged, fight.Rival.Let);
        Assert.DoesNotContain("left for dead", fight.Rival.Grudge);
        fight.Rivals.Bandaged(fight.World, fight.Hollin, "Leaf");
        Assert.Single(fight.Rivals.All);
    }

    static Fight Coming(Mind mind)
    {
        var fight = new Fight(drop: false, truces: true, downed: true);
        fight.SquadLeaves();
        fight.Rival.Let = LetBe.Bandaged;
        fight.Rival.Mind = mind;                                         // as if they'd made up their mind already
        fight.Hunt();
        Assert.Equal(mind, fight.Rival.Mind);
        fight.Move(fight.Bram, Ground + Vector3.UnitZ * 9000);
        return fight;
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_grateful_rival_comes_up_in_peace_says_so_and_goes(bool struckAfter)
    {
        Mercy();
        using var fight = Coming(Mind.Grateful);
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 1500);
        fight.Pass();
        string all() => string.Join("\n", fight.Log);
        Assert.True(Truces.Holds(fight.World, fight.Band!.Id), all());
        Assert.True(fight.Rival.Phase == RivalsSystem.Phase.Hunting, all());
        fight.Move(fight.Leaf, fight.World.Characters.Next[fight.Hollin.Slot].Position + Vector3.UnitX * 100);
        fight.Pass();
        Assert.True(fight.Rival.Phase == RivalsSystem.Phase.Settled, all());
        Assert.True(Any(r => RivalStoryRules.Square(true, r), fight.Said(fight.Hollin)), fight.Said(fight.Hollin));
        Assert.True(Truces.Holds(fight.World, fight.Band.Id), all());
        Assert.True(WalkingOff(fight), all());                           // no party to walk with: on their own feet
        fight.Reload();
        Assert.Equal(RivalsSystem.Phase.Settled, fight.Rival.Phase);
        for (int i = 0; i < 3; i++) { fight.World.GameHours += 40; fight.Pass(); }
        Assert.Equal(RivalsSystem.Phase.Settled, fight.Rival.Phase);     // and they stay that way
        if (!struckAfter) return;
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Leaf, fight.Hollin), fight.Cold, fight.World.Characters.Cold(fight.Leaf.Slot), "Leaf", false);
        Assert.Equal((RivalsSystem.Phase.Hunting, Mind.Bitter, true), (fight.Rival.Phase, fight.Rival.Mind, fight.Rival.Spent));
    }

    [SkippableTheory]
    [InlineData("Grateful", "is looking for", "is hunting")]
    [InlineData("Torn", "is hunting", "is looking for")]
    [InlineData("Bitter", "is hunting", "is looking for")]
    public void One_who_comes_to_call_it_square_is_not_said_to_be_hunting(string mind, string says, string not)
    {
        Mercy();
        using var fight = Coming(Enum.Parse<Mind>(mind));
        var told = fight.Log.Where(m => m.Contains("Word on the road: ")).ToList();
        Assert.Contains(told, m => m.Contains(says));
        Assert.DoesNotContain(told, m => m.Contains(not));
    }

    [SkippableFact]
    public void A_hunts_time_waits_for_one_who_is_out_cold_two_days_at_most()
    {
        Mercy();
        using var fight = Coming(Mind.Bitter);
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 9000);
        fight.Pass();
        double gives = fight.Rival.Next;
        Out(fight.Cold, true);
        fight.Pass();
        for (int h = 0; h < 10; h++) { fight.World.GameHours += 1; fight.Pass(); Out(fight.Cold, true); }
        Assert.InRange(fight.Rival.Next, gives + 9.5, gives + 12);
        for (int h = 0; h < 60; h++) { fight.World.GameHours += 1; Out(fight.Cold, true); fight.Pass(); }
        Assert.Equal(gives + RivalsSystem.LaidUpMost, fight.Rival.Next, 3);
        Out(fight.Cold, false);
    }

    [SkippableFact]
    public void What_a_rival_is_to_the_squad_decides_what_they_say_and_whether_they_pay()
    {
        Mercy();
        using var fight = Coming(Mind.Bitter);
        int now() => RivalsSystem.StandingOf(fight.World, fight.Hollin);
        Assert.Equal((3, 0, 0), (now(), RivalsSystem.StandingOf(fight.World, fight.Leaf), RivalsSystem.StandingOf(fight.World, CharacterId.None)));
        fight.Rival.OfferUntil = fight.World.GameHours + 5;
        Assert.Equal(0, now());                                          // asking to join
        fight.Rival.OfferUntil = 0;
        fight.Rival.Mind = Mind.Grateful;
        Assert.Equal(1, now());
        (fight.Rival.Phase, fight.Rival.Quit) = (RivalsSystem.Phase.Settled, Quit.No);
        Assert.Equal(1, now());
        fight.Rival.Quit = Quit.Gone;
        Assert.Equal(2, now());
        fight.Rival.Turned = true;
        Assert.Equal(0, now());
        fight.Rival.Phase = RivalsSystem.Phase.Dead;
        Assert.Equal(0, now());
    }

    [SkippableFact]
    public void Struck_on_the_way_they_hunt_on()
    {
        Mercy();
        using var fight = Coming(Mind.Grateful);
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 1500);
        fight.Pass();
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Leaf, fight.Hollin), fight.Cold, fight.World.Characters.Cold(fight.Leaf.Slot), "Leaf", false);
        Assert.Equal(Mind.Bitter, fight.Rival.Mind);                      // at once, truce or no truce
        Truces.Struck(fight.World, fight.Cold);                          // as Notoriety's watch does
        fight.Move(fight.Leaf, fight.World.Characters.Next[fight.Hollin.Slot].Position + Vector3.UnitX * 100);
        fight.Pass();
        Assert.Equal((RivalsSystem.Phase.Hunting, Mind.Bitter), (fight.Rival.Phase, fight.Rival.Mind));
        Assert.False(Truces.Holds(fight.World, fight.Band!.Id));
    }

    [SkippableTheory]
    [InlineData("Torn", true)]
    [InlineData("Bitter", false)]
    public void A_torn_rival_who_wins_lets_them_be_once(string mind, bool spares)
    {
        Mercy();
        using var fight = Coming(Enum.Parse<Mind>(mind));
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 150);
        var leaf = fight.World.Characters.Cold(fight.Leaf.Slot)!;
        leaf.Medical ??= new MedicalState([]);
        Out(leaf, true);
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Hollin, fight.Leaf), leaf, fight.Cold, null, false);
        fight.Rivals.FightEnded(fight.World, won: false);
        Assert.Equal(1, fight.Rival.Wins);
        Assert.Equal(spares, Any(r => RivalStoryRules.Spared(true, r), fight.Said(fight.Hollin)));
        Assert.Equal(spares, Truces.Holds(fight.World, fight.Band!.Id));
        Assert.Equal(spares, fight.Rival.Spent);
        Assert.Equal((LetBe.None, Mind.Open, RivalsSystem.Phase.Recovering), (fight.Rival.Let, fight.Rival.Mind, fight.Rival.Phase));
        Out(leaf, false);
        Assert.Equal(spares, WalkingOff(fight));
    }

    // ---- from a review of the code, 2026-12-29 ----

    /// <summary>Nobody free to talk is no reason to attack: they were sent at a squad asleep in its camp.</summary>
    [SkippableFact]
    public void A_grateful_rival_waits_for_somebody_to_talk_to()
    {
        Mercy();
        using var fight = Coming(Mind.Grateful);
        fight.Move(fight.Leaf, fight.World.Characters.Next[fight.Hollin.Slot].Position + Vector3.UnitX * 100);
        var leaf = fight.World.Characters.Cold(fight.Leaf.Slot)!;
        leaf.Medical ??= new MedicalState([]);
        Out(leaf, true);
        fight.Pass();
        Assert.True(Truces.Holds(fight.World, fight.Band!.Id), string.Join("\n", fight.Log));
        Assert.Equal((RivalsSystem.Phase.Hunting, Mind.Grateful, ""), (fight.Rival.Phase, fight.Rival.Mind, fight.Said(fight.Hollin)));
        Out(leaf, false);
        fight.Pass();
        Assert.Equal(RivalsSystem.Phase.Settled, fight.Rival.Phase);
    }

    /// <summary>Two players' squads on a server: the truce is with the one they beat, not with whoever comes first in the table. (One world here has one
    /// player, whose whole squad a truce covers, so only the choice is tested.)</summary>
    [Fact]
    public void The_nearest_of_the_squad_is_the_one_a_truce_is_with()
    {
        using var world = W.World();
        W.Spawn(world, "Leaf", W.Player, Ground + Vector3.UnitX * 90000);
        var bram = W.Spawn(world, "Bram", W.Player, Ground + Vector3.UnitX * 150);
        W.Spawn(world, "Hollin", W.Bandits, Ground);
        var nearest = typeof(RivalsSystem).GetMethod("NearestOfTheSquad", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(bram, ((CharacterId, Vector3, float)?)nearest.Invoke(null, [world, Ground, float.MaxValue]) is { } found ? found.Item1 : CharacterId.None);
        Assert.Null(nearest.Invoke(null, [world, Ground, 100f]));
    }

    /// <summary>Their band came back at the squad: hitting back breaks no peace.</summary>
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Hitting_back_breaks_no_peace(bool theyStarted)
    {
        Mercy();
        using var fight = Coming(Mind.Grateful);
        fight.Move(fight.Leaf, fight.World.Characters.Next[fight.Hollin.Slot].Position + Vector3.UnitX * 100);
        fight.Pass();
        Assert.Equal(RivalsSystem.Phase.Settled, fight.Rival.Phase);
        Truces.End(fight.World, fight.Band!.Id, "test");
        var leaf = fight.World.Characters.Cold(fight.Leaf.Slot)!;
        if (theyStarted) fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Hollin, fight.Leaf), leaf, fight.Cold, null, false);
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Leaf, fight.Hollin), fight.Cold, leaf, "Leaf", false);
        Assert.Equal(theyStarted ? RivalsSystem.Phase.Settled : RivalsSystem.Phase.Hunting, fight.Rival.Phase);
    }

    /// <summary>Gone their own way is for good: a load doesn't start them walking again.</summary>
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_one_still_walking_off_is_seen_off_after_a_load(bool gone)
    {
        Mercy();
        using var fight = Coming(Mind.Grateful);
        fight.Move(fight.Leaf, fight.World.Characters.Next[fight.Hollin.Slot].Position + Vector3.UnitX * 100);
        fight.Pass();
        Assert.True(fight.Rival.Escaping);
        if (gone) { fight.Move(fight.Leaf, Ground + Vector3.UnitZ * 90000); fight.Pass(); Assert.False(fight.Rival.Escaping); }
        fight.Reload();
        Assert.Equal(!gone, fight.Rival.Escaping);
    }

    /// <summary>A new rival takes an empty place before that of one who is done with the squad: hit, that one has to be there to come back.</summary>
    [SkippableFact]
    public void One_who_is_done_is_the_last_to_be_forgotten()
    {
        Mercy();
        using var fight = Coming(Mind.Grateful);
        fight.Move(fight.Leaf, fight.World.Characters.Next[fight.Hollin.Slot].Position + Vector3.UnitX * 100);
        fight.Pass();
        Assert.Equal(RivalsSystem.Phase.Settled, fight.Rival.Phase);
        fight.World.GameHours += 200;
        var other = W.Spawn(fight.World, "Tamsin", W.Bandits, Ground + Vector3.UnitX * 200);
        var cold = fight.World.Characters.Cold(other.Slot)!;
        cold.Medical = new MedicalState([]) { Blood = 95 };
        LwDeeds.For(fight.World)!.Record.FightLook(["Leaf"], []);
        Out(cold, true);
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Leaf, other), cold, fight.World.Characters.Cold(fight.Leaf.Slot), "Leaf", true);
        fight.Rivals.FightEnded(fight.World, won: true);
        Assert.True(fight.Rivals.All.Count() == 2, string.Join("\n", fight.Log));
        Assert.Contains(fight.Rivals.All, r => r.Phase == RivalsSystem.Phase.Settled);
    }

    /// <summary>The squad has their arm in a pack when they set out: no gratitude, whether they'd have fetched it or not.</summary>
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nobody_is_grateful_to_whoever_has_their_arm(bool picked)
    {
        Need();
        Mercy();
        int grateful = 0;
        for (int i = 0; i < 12; i++)
        {
            using var fight = new Fight(keeps: false, downed: true);
            fight.SquadLeaves();
            fight.Rival.Let = LetBe.Bandaged;
            fight.Rival.Grudge = "barely survived your squad";
            fight.Rival.Returns = i;                                     // another roll
            if (picked) { var lying = Assert.Single(fight.World.GroundItems.All); fight.World.GroundItems.Take(lying.Id); fight.LeafBag.Add(lying.Item); }
            fight.Hunt();
            if (fight.Rival.Mind == Mind.Grateful) grateful++;
        }
        Assert.Equal(picked, grateful == 0);
    }

    /// <summary>They come for the squad and are put down once more: beaten <paramref name="before"/> times running until now.</summary>
    static Fight BeatenAgain(int before, bool down = true)
    {
        var fight = Coming(Mind.Bitter);
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 150);
        fight.Rival.Beaten = before;
        Out(fight.Cold, down);
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Leaf, fight.Hollin), fight.Cold, fight.World.Characters.Cold(fight.Leaf.Slot), "Leaf", false);
        fight.Rivals.FightEnded(fight.World, won: true);
        return fight;
    }

    // roadmap 2.199 e, the user's idea of 2026-12-28
    [SkippableTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Put_down_too_often_in_a_row_they_say_so_and_go(bool near, bool struckAfter)
    {
        Mercy();
        using var fight = BeatenAgain(5);
        string all() => string.Join("\n", fight.Log);
        Assert.True((fight.Rival.Beaten, fight.Rival.Quit) == (6, Quit.Due), all());
        fight.Rival.Stabilized = true;                                                    // their one treatment would wake them at once here
        fight.World.GameHours = fight.Rival.Next + 1;                                     // out cold past the day they'd have set out again
        fight.Pass();
        Assert.True(fight.Rival.Phase == RivalsSystem.Phase.Recovering, all());           // still lying there: nothing said
        Assert.Equal("", fight.Said(fight.Hollin));
        Assert.DoesNotContain("got away again", all());
        fight.Reload();
        Assert.Equal((6, Quit.Due), (fight.Rival.Beaten, fight.Rival.Quit));
        Out(fight.Cold, false);
        if (!near) { fight.Move(fight.Leaf, Ground + Vector3.UnitZ * 9000); fight.Move(fight.Bram, Ground + Vector3.UnitZ * 9000); }
        else fight.Move(fight.Leaf, fight.World.Characters.Next[fight.Hollin.Slot].Position + Vector3.UnitX * 100);
        fight.Pass();
        Assert.True((fight.Rival.Phase, fight.Rival.Quit) == (RivalsSystem.Phase.Settled, Quit.Gone), all());
        Assert.Equal(near, Any(RivalStoryRules.Done, fight.Said(fight.Hollin)));
        Assert.Equal(near, Truces.Holds(fight.World, fight.Band!.Id));
        Assert.Contains(near ? "has had enough, and won't be back" : "Word on the road", all());
        var deeds = LwDeeds.For(fight.World)!;
        Assert.Contains(deeds.Record.StoryOf(fight.Rival.Name, 0, 10), e => e.Contains("was put down 6 times running, and gave up."));
        Assert.Contains(deeds.Record.Tales, t => t.Rival && t.Others.Contains(fight.Rival.Name));
        if (near)
        {
            fight.World.RunTicks((int)(6 / fight.World.TickSeconds));
            Assert.True(Any(RivalStoryRules.Farewell, fight.Said(fight.Leaf)), fight.Said(fight.Leaf));
        }
        fight.Reload();
        for (int i = 0; i < 3; i++) { fight.World.GameHours += 100; fight.Pass(); }
        Assert.Equal((RivalsSystem.Phase.Settled, Quit.Gone), (fight.Rival.Phase, fight.Rival.Quit));
        if (!struckAfter) return;
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Leaf, fight.Hollin), fight.Cold, fight.World.Characters.Cold(fight.Leaf.Slot), "Leaf", false);
        Assert.Equal((RivalsSystem.Phase.Hunting, Quit.Never, 0), (fight.Rival.Phase, fight.Rival.Quit, fight.Rival.Beaten));
        Assert.Empty(deeds.Record.Tales);
    }

    // the Steam build's save has the beatings of those who may join, not how many running
    [Theory]
    [InlineData(2, 0, 2)]
    [InlineData(9, 0, 3)]
    [InlineData(9, 1, 0)]
    public void A_rival_from_an_older_save_starts_with_the_beatings_on_record(int defeats, int wins, int beaten)
    {
        using var fight = new Fight(drop: false);
        (fight.Rival.Defeats, fight.Rival.Returns, fight.Rival.Wins) = (defeats, 12, wins);
        (fight.Rival.Beaten, fight.Rival.Let) = (0, LetBe.None);
        fight.Rival.Faced.Clear();
        fight.Reload();
        Assert.Equal((beaten, Quit.No), (fight.Rival.Beaten, fight.Rival.Quit));
    }

    [SkippableFact]
    public void Only_being_put_down_counts_and_a_win_starts_it_over()
    {
        Mercy();
        using var fight = BeatenAgain(2);
        Assert.Equal((3, Quit.No), (fight.Rival.Beaten, fight.Rival.Quit));
        using var ran = BeatenAgain(5, down: false);
        Assert.Equal((5, Quit.No), (ran.Rival.Beaten, ran.Rival.Quit));
        Out(fight.Cold, false);
        fight.World.GameHours += 13;
        var leaf = fight.World.Characters.Cold(fight.Leaf.Slot)!;
        leaf.Medical ??= new MedicalState([]);
        Out(leaf, true);
        fight.Rivals.Hit(fight.World, W.Hit(fight.World, fight.Hollin, fight.Leaf), leaf, fight.Cold, null, false);
        fight.Rivals.FightEnded(fight.World, won: false);
        Assert.Equal((1, 0), (fight.Rival.Wins, fight.Rival.Beaten));
    }

    /// <summary>Sent on their way at the next look (this world has no legs: where they go was seen in the game).</summary>
    static bool WalkingOff(Fight fight)
    {
        typeof(CharacterCold).GetProperty("Running")!.SetValue(fight.Cold, null);
        fight.Pass();
        return fight.Cold.Running?.Row == Meitou.Data.Gameplay.Ai.TaskType.TravelToTargetPackage;
    }

    [SkippableFact]
    public void Somebody_elses_arm_is_left_alone()
    {
        Need();
        using var fight = new Fight(ownStump: false);
        Assert.Equal(LimbStory.None, fight.Rival.Limb);
        fight.SquadLeaves();
        Assert.Single(fight.World.GroundItems.All);
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Looted_they_say_so_on_waking_while_the_squad_is_near(bool near)
    {
        Need();
        using var fight = new Fight();
        fight.SquadLeaves();
        fight.Hunt();
        fight.Rival.Phase = RivalsSystem.Phase.Recovering;
        fight.Rival.Next = 1e6;
        fight.Loot();
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * (near ? 200 : 2000));
        fight.Pass();
        Assert.Equal(near, Any(r => RivalStoryRules.Waking(true, r), fight.Said(fight.Hollin)));
        Assert.Equal(near ? LimbStory.Said : LimbStory.Looted, fight.Rival.Limb);
        fight.Reload();
        Assert.Equal(near ? LimbStory.Said : LimbStory.Looted, fight.Rival.Limb);    // still owed after a load, or not said again
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void At_the_next_meeting_they_say_so_only_if_the_squad_still_has_it(bool has)
    {
        Need();
        using var fight = new Fight();
        fight.SquadLeaves();
        fight.Hunt();
        fight.Loot();
        fight.Pass();
        Assert.Equal(LimbStory.Looted, fight.Rival.Limb);
        if (!has) fight.LeafBag.Remove(fight.Limb(fight.LeafBag)!);
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 400);
        fight.Pass();
        Assert.Equal(has, Any(r => RivalStoryRules.Meeting(true, r), fight.Said(fight.Hollin)));
        Assert.Equal(LimbStory.Said, fight.Rival.Limb);
    }

    [Fact]
    public void Only_somebody_who_fought_them_sees_them_coming_and_once_a_hunt()
    {
        using var fight = new Fight(drop: false);
        Assert.Equal(["Leaf"], fight.Rival.Faced);
        fight.SquadLeaves();
        fight.Hunt();
        Assert.False(fight.Rival.Spotted);
        fight.Move(fight.Bram, Ground + Vector3.UnitX * 900);
        fight.Pass();
        Assert.False(fight.Rival.Spotted);                               // Bram wasn't in that fight
        Assert.Equal("", fight.Said(fight.Bram));
        fight.Move(fight.Leaf, Ground + Vector3.UnitX * 950);
        fight.Pass();
        Assert.True(fight.Rival.Spotted);
        string name = fight.Rival.Name;
        Assert.True(Any(r => RivalStoryRules.SeenComing(name, false, false, 0, true, r), fight.Said(fight.Leaf)), fight.Said(fight.Leaf));
        fight.Reload();
        Assert.True(fight.Rival.Spotted);
        Assert.Equal(["Leaf"], fight.Rival.Faced);
        for (int i = 0; i < 3; i++) fight.Pass();                        // the first line is long gone by then
        Assert.Single(fight.Log, l => l.Contains(" coming: "));
    }
}

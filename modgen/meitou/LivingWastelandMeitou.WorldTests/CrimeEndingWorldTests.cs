using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Meitou 0.26.3 (VlcekM/MeitouClient#1987): a cleared bounty says why and where. Skipped on older clients.</summary>
[Collection("settings")]
public sealed class CrimeEndingWorldTests
{
    static readonly Vector3 Squin = new(20000, 150, 20000);

    // true on clients with the ending members (and then CrimeEndings must have found them), false on older ones
    static bool Native
    {
        get
        {
            bool native = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.CrimeEvent")?.GetProperty("EndReason") is not null;
            Assert.Equal(native, CrimeEndings.Available);
            return native;
        }
    }

    static (SimWorld World, LwDeeds Deeds, int Site, int Law, CharacterId Leaf, CharacterId Local) Scene(LwSystem? state = null)
    {
        var town = W.Rec("town-squin", FcsRecordType.Town, "Squin");
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([town], [new TownPlacement("i-squin", "town-squin", Squin, null)]);
        var world = state is null ? W.World(new LwDeedsSystem([], data)) : W.World(new LwDeedsSystem([], data), state);
        var leaf = W.Spawn(world, "Leaf", W.Player, Squin);
        var local = W.Spawn(world, "Local", W.Bandits, Squin + Vector3.UnitX * 60);
        world.RunTicks(2);
        int site = Enumerable.Range(0, data.Sites.Count).First(i => data.Sites[i].Town.Name == "Squin");
        var deeds = LwDeeds.For(world)!;
        deeds.Heat.AddCrime("Squin", deeds.FactionName(W.Bandits), 20);
        deeds.Heat.AddBlood("Squin", deeds.FactionName(W.Bandits), 6);
        return (world, deeds, site, W.Bandits, leaf, local);
    }

    // all by reflection: the tests also build against Meitou releases whose crime notice is older
    static object Notice(SimWorld world, string kind, CharacterId culprit, int faction, string reason, int site)
    {
        var type = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.CrimeEvent")!;
        var parameters = type.GetConstructors().Single(c => c.GetParameters().Length == 7).GetParameters();
        object notice = Activator.CreateInstance(type, world.Tick, Enum.Parse(parameters[1].ParameterType, kind), culprit,
            Activator.CreateInstance(parameters[3].ParameterType), faction, 500, CharacterId.None)!;
        type.GetProperty("EndReason")!.SetValue(notice, Enum.Parse(type.GetProperty("EndReason")!.PropertyType, reason));
        var town = type.GetProperty("EndTown")!.PropertyType;
        type.GetProperty("EndTown")!.SetValue(notice, town.GetMethod("OfSite")!.Invoke(null, [site]));
        return notice;
    }

    [SkippableTheory]
    [InlineData("PaidFine", "Leaf paid a fine at Squin and the bounty was dropped.")]
    [InlineData("Bailed", "Leaf was bailed out of the cells at Squin.")]
    [InlineData("SentenceServed", "Leaf served their sentence at Squin and was let go.")]
    public void A_settled_bounty_halves_that_towns_crime_heat_and_is_recorded(string reason, string line)
    {
        if (!Native) throw new SkipException("can't run here: !Native");
        var (world, deeds, site, law, leaf, _) = Scene();
        using var _w = world;
        LifecycleWatch.Crime(world, Notice(world, "Cleared", leaf, law, reason, site));
        Assert.Equal(16, deeds.Heat.Here("Squin"), 3); // crime 20 -> 10, blood 6 stays
        Assert.Contains(deeds.Record.History, h => h.Text == line);
    }

    [SkippableFact]
    public void A_debt_settled_with_another_law_leaves_the_towns_heat_but_is_recorded()
    {
        if (!Native) throw new SkipException("can't run here: !Native");
        var (world, deeds, site, _, leaf, _) = Scene();
        using var _w = world;
        LifecycleWatch.Crime(world, Notice(world, "Cleared", leaf, W.Player, "PaidFine", site));
        Assert.Equal(26, deeds.Heat.Here("Squin"), 3);
        Assert.Contains(deeds.Record.History, h => h.Text == "Leaf paid a fine at Squin and the bounty was dropped.");
    }

    [SkippableTheory]
    [InlineData("Cleared", "Pardoned", true)]
    [InlineData("Cleared", "Dialogue", true)]
    [InlineData("Lapsed", "TimerElapsed", true)]
    [InlineData("Cleared", "PaidFine", false)]
    public void Other_endings_and_other_peoples_bounties_change_nothing(string kind, string reason, bool squadmate)
    {
        if (!Native) throw new SkipException("can't run here: !Native");
        var (world, deeds, site, law, leaf, local) = Scene();
        using var _w = world;
        int notes = deeds.Record.History.Count;
        LifecycleWatch.Crime(world, Notice(world, kind, squadmate ? leaf : local, law, reason, site));
        Assert.Equal(26, deeds.Heat.Here("Squin"), 3);
        Assert.Equal(notes, deeds.Record.History.Count);
    }

    [SkippableTheory]
    [InlineData("Bailed", 500, 1000)]                       // bail costs twice the bounty
    [InlineData("Bailed", 499, 0)]
    [InlineData("SentenceServed", 5000, 0)]                 // nobody paid
    public void A_dear_bail_is_kept_for_the_squad_to_talk_about(string reason, int bounty, int cats)
    {
        if (!Native) throw new SkipException("can't run here: !Native");
        var (world, deeds, site, law, leaf, _) = Scene();
        using var _w = world;
        LifecycleWatch.Crime(world, WithBounty(Notice(world, "Cleared", leaf, law, reason, site), bounty));
        Assert.Equal(cats > 0 ? [("Leaf", cats, false)] : [], deeds.Record.Tales.Select(t => (t.Who, t.Cats, t.Stand)));
    }

    static IDictionary Barks(SimWorld world) =>
        (IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;

    static HashSet<string> Lines(Func<ulong, string> line) => Enumerable.Range(0, 64).Select(r => line((ulong)r)).ToHashSet();

    [SkippableTheory]
    [InlineData("SentenceServed", 5000, false)]
    [InlineData("Bailed", 500, true)]
    public void A_squadmate_let_out_of_the_cells_speaks_then_a_local_remarks_and_a_second_stay_is_noticed(string reason, int bounty, bool reload)
    {
        if (!Native) throw new SkipException("can't run here: !Native");
        Assert.True(LastingActors.Available);
        var settings = LwMod.Settings;
        var old = (settings.WitnessesRememberFaces, settings.Talk);
        try
        {
            settings.WitnessesRememberFaces = true;
            settings.Talk = 100;
            var town = W.Rec("town-squin", FcsRecordType.Town, "Squin");
            town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var data = W.Data([town], [new TownPlacement("i-squin", "town-squin", Squin, null)]);
            var state = new LwSystem(null, null, data);
            var (world, _, site, law, leaf, local) = Scene(state);
            using var _w = world;
            bool bailed = reason == "Bailed";
            var barks = Barks(world);

            for (int stay = 1; stay <= 2; stay++)
            {
                LifecycleWatch.Crime(world, WithBounty(Notice(world, "Cleared", leaf, law, reason, site), bounty));
                world.RunTicks(2);
                if (reload)
                {
                    using var section = new MemoryStream();
                    state.Write(section);
                    Assert.Contains("TRM1", System.Text.Encoding.UTF8.GetString(section.ToArray()));
                    section.Position = 0;
                    state.Read(section);
                }
                world.RunTicks(150);
                Assert.Contains(Lines(r => TownRemarkRules.WalkedFree(bailed, r)), line => barks[leaf]?.ToString()?.Contains(line) == true);
                Assert.False(barks.Contains(local)); // one remark a pass: the squadmate first
                world.RunTicks(150);
                int times = stay;
                Assert.Contains(Lines(r => TownRemarkRules.Released("Dust Bandits", bailed, bounty, times, r)),
                    line => barks[local]?.ToString()?.Contains(line) == true);
                if (stay == 2) Assert.Contains(Lines(r => TownRemarkRules.Released("Dust Bandits", bailed, bounty, 2, r)),
                    line => line.Contains("again", StringComparison.OrdinalIgnoreCase) || line.Contains("How many", StringComparison.Ordinal));
                barks.Remove(leaf);
                barks.Remove(local);
                world.RunTicks(600);
                Assert.False(barks.Contains(leaf) || barks.Contains(local)); // once each
            }
        }
        finally { (settings.WitnessesRememberFaces, settings.Talk) = old; }
    }

    static object WithBounty(object notice, int bounty)
    {
        var type = notice.GetType();
        object copy = Activator.CreateInstance(type, type.GetProperty("Tick")!.GetValue(notice), type.GetProperty("Kind")!.GetValue(notice),
            type.GetProperty("Culprit")!.GetValue(notice), type.GetProperty("Code")!.GetValue(notice), type.GetProperty("Faction")!.GetValue(notice),
            bounty, CharacterId.None)!;
        foreach (var name in new[] { "EndReason", "EndTown" }) type.GetProperty(name)!.SetValue(copy, type.GetProperty(name)!.GetValue(notice));
        return copy;
    }

    [SkippableTheory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_bounty_payout_is_remarked_on_and_someone_known_is_talked_about_later(bool known, bool dead)
    {
        var payment = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.BountyPayment");
        if (payment is null) throw new SkipException("can't run here: payment is null");
        Assert.True(LastingActors.Available);
        var settings = LwMod.Settings;
        var old = (settings.WitnessesRememberFaces, settings.Talk);
        try
        {
            settings.WitnessesRememberFaces = true;
            settings.Talk = 100;
            var town = W.Rec("town-squin", FcsRecordType.Town, "Squin");
            town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var data = W.Data([town, W.Rec("peel-t", FcsRecordType.Character, "Peel")], [new TownPlacement("i-squin", "town-squin", Squin, null)]);
            var state = new LwSystem(null, null, data);
            var (world, _, _, law, leaf, local) = Scene(state);
            using var _w = world;
            var outlaw = W.Spawn(world, "Peel", W.Bandits, Squin + Vector3.UnitZ * 400); // out of sight: not taken for a local
            if (known) world.Uniques.Bind("peel-t", outlaw);
            if (dead) typeof(Meitou.Simulation.Bodies.MedicalState).GetProperty("Dead")!.SetValue(world.Characters.Cold(outlaw.Slot)!.Medical, true);
            world.RunTicks(2);
            LifecycleWatch.BountyPaid(world, Activator.CreateInstance(payment, world.Tick, leaf, outlaw, law, 2000)!);
            world.RunTicks(150);
            var barks = Barks(world);
            string? name = known ? "Peel" : null;
            Assert.Contains(Lines(r => TownRemarkRules.BountyPaid("Dust Bandits", name, dead, 2000, r)),
                line => barks[local]?.ToString()?.Contains(line) == true);
            barks.Remove(local);
            world.GameHours += 7;
            world.RunTicks(300);
            if (known) Assert.Contains(Lines(r => TownRemarkRules.BroughtInLater("Peel", r)), line => barks[local]?.ToString()?.Contains(line) == true);
            else Assert.False(barks.Contains(local));
        }
        finally { (settings.WitnessesRememberFaces, settings.Talk) = old; }
    }

    // a player's log (#2188): Bark's gate guards congratulated a squad Bark had marked hunted for burglary
    [SkippableFact]
    public void A_town_hunting_the_squad_does_not_congratulate_it_on_a_bounty()
    {
        var payment = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.BountyPayment");
        if (payment is null) throw new SkipException("can't run here: payment is null");
        Assert.True(LastingActors.Available);
        var settings = LwMod.Settings;
        var old = (settings.WitnessesRememberFaces, settings.Talk);
        try
        {
            settings.WitnessesRememberFaces = true;
            settings.Talk = 100;
            var town = W.Rec("town-squin", FcsRecordType.Town, "Squin");
            town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var data = W.Data([town, W.Rec("peel-t", FcsRecordType.Character, "Peel")], [new TownPlacement("i-squin", "town-squin", Squin, null)]);
            var state = new LwSystem(null, null, data);
            var (world, _, _, law, leaf, local) = Scene(state);
            using var _w = world;
            var outlaw = W.Spawn(world, "Peel", W.Bandits, Squin + Vector3.UnitZ * 400);
            world.Uniques.Bind("peel-t", outlaw);
            world.RunTicks(2);
            LifecycleWatch.BountyPaid(world, Activator.CreateInstance(payment, world.Tick, leaf, outlaw, law, 2000)!);
            // the test town has no residents, so it counts as closed and forgets its heat now and then: top it up each tick, as Bark's
            // burglaries did (a payout also forgives some)
            void Hot(int ticks)
            {
                for (int k = 0; k < ticks; k++)
                {
                    LwDeeds.For(world)!.Heat.AddCrime("Squin", "Dust Bandits", 40);
                    world.RunTicks(1);
                }
            }
            Hot(150);
            Assert.Equal("hunted", HeatMap.Tier(LwDeeds.For(world)!.Heat.Here("Squin")));
            var barks = Barks(world);
            Assert.False(barks.Contains(local));
            world.GameHours += 7;
            Hot(300);
            Assert.False(barks.Contains(local));   // the later "brought in" remark is held back too
        }
        finally { (settings.WitnessesRememberFaces, settings.Talk) = old; }
    }
}

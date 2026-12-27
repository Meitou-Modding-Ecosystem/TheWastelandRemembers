using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F9 and F10: who broke a march, and whose armies people talk about.</summary>
[Collection("settings")]
public sealed class MarchCreditWorldTests
{
    static PopulationData Towns()
    {
        var town = W.Rec("town-stack", FcsRecordType.Town, "Stack");
        town.References["faction"] = [new FcsReference("204-gamedata.base", 0, 0, 0)];
        return W.Data([town, W.Rec("hn", FcsRecordType.Faction, "The Holy Nation")], [new TownPlacement("i-stack", "town-stack", new Vector3(10000, 150, 10000), null)]);
    }

    [Theory]
    [InlineData(0, true, false, false)]       // stood and watched
    [InlineData(2, true, false, false)]       // a scuffle at the edge of it
    [InlineData(3, true, false, true)]
    [InlineData(3, false, false, false)]      // put someone else down near the march
    [InlineData(0, true, true, true)]         // fought before the update, when nobody counted: it keeps the credit it had
    public void A_march_is_broken_by_the_squad_only_when_it_put_marchers_down(int blows, bool marchers, bool fromBefore, bool credited)
    {
        var data = Towns();
        var pop = new PopulationSystem(data);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(new LwSystem(null, null, data), deeds);
        world.RunTicks(3);
        LwState.For(world).Population = pop;
        if (!fromBefore) LwState.For(world).Core.Set(Marches.Counting, 1);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "army", Faction = W.Bandits };
        world.Squads.Add(squad);
        var army = new Platoon { Id = world.Platoons.NextId(), Key = 9, Origin = 0, TemplateId = "army", Faction = W.Bandits, SquadId = squad.Id, State = PlatoonState.Loaded };
        world.Platoons.Add(army);
        var war = new WarManager { Faction = W.Bandits };
        var march = new CampaignInstance { Faction = W.Bandits, Id = 0, CampaignId = "campaign", Target = CampaignTown.OfSite(0), Phase = 0, FoughtPlayer = true };
        march.Platoons.Add(army.Id);
        war.Actives.Add(march);
        typeof(PopulationSystem).GetField("_wars", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pop, new WarManager[] { war });

        for (int i = 0; i < blows; i++)
        {
            var soldier = W.Spawn(world, "Soldier " + i, W.Bandits, new Vector3(10, 150, i * 10), squad: marchers ? squad.Id : -1);
            world.Characters.Cold(soldier.Slot)!.Medical!.KnockOut(1000);
            deeds.HitResolved(world, W.Hit(world, leaf, soldier));
        }
        var log = LwMod.Log;
        var lines = new List<string>();
        LwMod.Log = lines.Add;
        try
        {
            Marches.Watch(world, pop, data);
            march.Phase = 2;
            for (int i = 0; i < 5; i++) Marches.Watch(world, pop, data);       // the game keeps a march for three hours after its end
        }
        finally { LwMod.Log = log; }
        Assert.True(lines.Count(l => l.Contains("ended with the squad near") || l.Contains("broke") || l.Contains("threw")) <= 1, string.Join("\n", lines));
        Assert.Equal(credited ? 1 : 0, LwDeeds.For(world)!.Record.CrewStat("marches_broken"));
    }

    // review of di: the guild has a town of its own elsewhere, and so kept Heft's grudge for its shop there
    [Fact]
    public void A_guild_with_a_shop_in_town_cannot_hold_the_town()
    {
        static FcsRecord Town(string id, string name, string faction, string? becomes = null)
        {
            var t = W.Rec(id, FcsRecordType.Town, name);
            t.References["faction"] = [new FcsReference(faction, 0, 0, 0)];
            if (becomes is not null) t.References["override town"] = [new FcsReference(becomes, 0, 0, 0)];
            return t;
        }
        var data = W.Data([W.Rec("uc", FcsRecordType.Faction, "United Cities"), W.Rec("tg", FcsRecordType.Faction, "Traders Guild"), W.Rec("rebels", FcsRecordType.Faction, "Empire Peasants"),
                Town("heft", "Heft", "uc", "heft-fallen"), Town("heft-fallen", "Heft (override) rebels", "rebels"), Town("edge", "Trader's Edge", "tg")],
            [new TownPlacement("a", "heft", new Vector3(10000, 150, 10000), null), new TownPlacement("b", "edge", new Vector3(90000, 150, 90000), null)]);
        bool holds(string town, string who) => TownHeatSite.CanHold(data, town, who, i => i >= 0 && i < data.Factions.Count ? data.Factions[i].Name : "");
        Assert.False(holds("Heft", "Traders Guild"));
        Assert.True(holds("Trader's Edge", "Traders Guild"));
        Assert.True(holds("Heft", "United Cities"));
        Assert.True(holds("Heft", "Empire Peasants"));                 // it can fall to them, so a grudge of theirs is their own
        Assert.True(holds("Some modded town", "Traders Guild"));       // not known: left as it is
    }

    [Fact]
    public void A_siege_another_mod_reports_is_an_army_on_the_move()
    {
        var data = Towns();
        var news = new NewsSystem(data);
        using var world = W.World(news);
        W.Spawn(world, "Leaf", W.Player, new Vector3(-90000, 150, -90000));
        world.RunTicks(3);
        Assert.False(WarNews.Besieging(world, "The Holy Nation"));
        news.Report("siege-began", "Stack", "Holy Nation", "", 60, "pza.dustlife");
        world.RunTicks(700);
        Assert.True(WarNews.Besieging(world, "The Holy Nation"));
        Assert.True(WarNews.Besieging(world, "The Holy Nation", "Stack"));
        Assert.False(WarNews.Besieging(world, "The Holy Nation", "Squin"));
        Assert.False(WarNews.Besieging(world, "United Cities"));
        news.Report("siege-broken", "Stack", "", "", 60, "pza.dustlife");
        world.RunTicks(700);
        Assert.False(WarNews.Besieging(world, "The Holy Nation"));
    }
}

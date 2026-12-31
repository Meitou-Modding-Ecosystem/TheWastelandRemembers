using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using World = Meitou.Simulation.World;

// Jame (2026-12-23, roadmap 2.154): "every single NPC in a squad can be spoken with to offer jobs". One person a squad does now.
[Collection("settings")]
public sealed class OfferGiverWorldTests
{
    // Two offers the squad shares, and one only the scout's own dialogue holds.
    const string Parcel = "offer-parcel-t", Bounty = "offer-bounty-t", Letter = "offer-letter-t", Gang = "gang-t", Talk = "talk-t", Greeting = "hello-t";
    static readonly Dictionary<string, int> offers = new() { [Parcel] = 1, [Bounty] = 2, [Letter] = 3 };

    static PopulationData Data()
    {
        FcsRecord Dialogue(string id) => W.Rec(id, FcsRecordType.Dialogue, id);
        FcsRecord Person(string name, bool sells = false)
        {
            var r = W.Rec("r-" + name, FcsRecordType.Character, name);
            r.Bools["is trader"] = sells;
            return r;
        }
        var talk = W.Rec(Talk, FcsRecordType.DialoguePackage, "Gang talk");
        talk.References["dialogs"] = [new FcsReference(Parcel, 1, 0, 0), new FcsReference(Bounty, 1, 0, 0), new FcsReference(Greeting, 1, 0, 0)];
        var gang = W.Rec(Gang, FcsRecordType.SquadTemplate, "Gang");
        gang.References["dialog leader"] = [new FcsReference(Talk, 0, 0, 0)];
        gang.References["dialog squad"] = [new FcsReference(Talk, 0, 0, 0)];
        var scout = Person("Scout");
        scout.References["dialogue"] = [new FcsReference(Letter, 0, 0, 0)];
        return W.Data([Dialogue(Parcel), Dialogue(Bounty), Dialogue(Letter), Dialogue(Greeting), talk, gang, scout,
            Person("Captain"), Person("Boss", sells: true), Person("Guard"), Person("Starving Vagrant")]);
    }

    static (World World, Squad Squad) Squad(params string[] names)
    {
        var world = W.World();
        LwState.Register(world, new LwState { Data = Data() });
        var squad = new Squad { Id = world.Squads.NextId(), Name = "Gang", TemplateId = Gang, Faction = W.Bandits };
        world.Squads.Add(squad);
        for (int i = 0; i < names.Length; i++)
            squad.Members.Add(W.Spawn(world, names[i], W.Bandits, new Vector3(10 * i, 150, 0), squad: squad.Id));
        squad.Leader = squad.Members[0];
        return (world, squad);
    }

    /// <summary>What each member would offer now, by offer number.</summary>
    static string[] Offered(World world, Squad squad, LwMod.BusinessSpeakers? business = null) =>
        [.. squad.Members.Select(m => string.Concat(offers.Values.Where(n => OfferGivers.Makes(world, m, n, offers, business))))];

    [SkippableFact]
    public void A_squad_sent_after_the_player_offers_nothing()
    {
        if (!Pursuit.HasTags) throw new SkipException("Meitou without marks on parties");
        var (world, squad) = Squad("Captain", "Guard");
        using var _ = world;
        var party = Pursuit.NewPlatoon(("SquadId", squad.Id));
        world.Platoons.Add(party);
        Assert.Equal(["12", ""], Offered(world, squad));
        world.RunTicks(1);
        Assert.True(Pursuit.Mark(party, "lw:crew:test"));
        Assert.Equal(["", ""], Offered(world, squad));
    }

    [Fact]
    public void Only_the_leader_offers_what_they_all_could()
    {
        var (world, squad) = Squad("Captain", "Guard", "Guard");
        using var _ = world;
        Assert.Equal(["12", "", ""], Offered(world, squad));
    }

    [Fact]
    public void Whoever_has_the_most_to_offer_does_it_all()
    {
        var (world, squad) = Squad("Captain", "Guard", "Scout");
        using var _ = world;
        Assert.Equal(["", "", "123"], Offered(world, squad));
    }

    [Fact]
    public void Someone_else_offers_for_a_leader_who_sells_or_has_no_standing()
    {
        foreach (string leader in new[] { "Boss", "Starving Vagrant" })
        {
            var (world, squad) = Squad(leader, "Guard", "Guard");
            using var _ = world;
            Assert.Equal(["", "12", ""], Offered(world, squad));
        }
    }

    [Fact]
    public void Someone_else_offers_for_a_leader_whose_talk_is_business()
    {
        var (world, squad) = Squad("Captain", "Guard");
        using var _ = world;
        Assert.Equal(["", "12"], Offered(world, squad, new LwMod.BusinessSpeakers(["r-Captain"])));
        Assert.Equal(["", ""], Offered(Later(world), squad, new LwMod.BusinessSpeakers([], [Gang], [Gang])));
    }

    [Fact]
    public void Someone_else_offers_once_the_leader_is_down_and_the_leader_again_when_back_up()
    {
        var (world, squad) = Squad("Captain", "Guard");
        using var _ = world;
        var medical = world.Characters.Cold(squad.Leader.Slot)!.Medical!;
        Assert.Equal(["12", ""], Offered(world, squad));
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(medical, true);
        Assert.Equal(["", "12"], Offered(Later(world), squad));
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(medical, false);
        Assert.Equal(["12", ""], Offered(Later(world), squad));
    }

    [Fact]
    public void A_prisoner_makes_no_offers_for_the_squad()
    {
        var (world, squad) = Squad("Captain", "Guard");
        using var _ = world;
        world.Characters.Cold(squad.Leader.Slot)!.InSomething = Meitou.Simulation.Locks.HeldState.Imprisoned;
        Assert.Equal(["", "12"], Offered(world, squad));
    }

    [Fact]
    public void Someone_alone_or_in_no_squad_still_offers()
    {
        var (world, squad) = Squad("Guard");
        using var _ = world;
        Assert.Equal(["12"], Offered(world, squad));
        var loner = W.Spawn(world, "Guard", W.Bandits, new Vector3(500, 150, 0));
        var vagrant = W.Spawn(world, "Starving Vagrant", W.Bandits, new Vector3(600, 150, 0));
        Assert.True(OfferGivers.Makes(world, loner, 1, offers, null));
        Assert.False(OfferGivers.Makes(world, vagrant, 1, offers, null));
    }

    static World Later(World world)
    {
        world.RunTicks(1);
        return world;
    }
}

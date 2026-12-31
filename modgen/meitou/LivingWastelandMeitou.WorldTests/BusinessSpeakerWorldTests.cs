using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Xunit;

// Roadmap 2.139 (Sonsee's report): job offers shared with a trader's package were stripped from every speaker. They stay now, and wait
// only for speakers made from a character record that trades, hires or pays.
public sealed class BusinessSpeakerWorldTests
{
    [Fact]
    public void Only_speakers_made_from_a_business_record_count_as_doing_business()
    {
        using var world = W.World();
        var trader = W.Spawn(world, "Swamp Trader", W.Bandits, Vector3.Zero);
        var villager = W.Spawn(world, "Swamper", W.Bandits, Vector3.UnitX * 10);
        var records = new LwMod.BusinessSpeakers(["r-Swamp Trader"]);

        Assert.True(LwMod.DoesBusiness(world, trader, records));                   // the trader keeps their menu
        Assert.False(LwMod.DoesBusiness(world, villager, records));                // the villager on the same package can offer the job
        Assert.False(LwMod.DoesBusiness(world, trader, new LwMod.BusinessSpeakers(null)));
        Assert.False(LwMod.DoesBusiness(world, CharacterId.None, records));
    }

    [Fact]
    public void Business_that_belongs_to_a_squad_counts_only_in_that_squad()
    {
        // "Holy Slave Processing" made every Paladin in the world a trader, so none offered a job (found 2026-12-22, before release)
        using var world = W.World();
        Squad Party(string template)
        {
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = template, Faction = W.Bandits };
            world.Squads.Add(squad);
            return squad;
        }
        CharacterId Join(Squad squad, bool leads)
        {
            var who = W.Spawn(world, "Paladin", W.Bandits, Vector3.Zero, squad: squad.Id);
            if (leads) squad.Leader = who;
            return who;
        }
        var (desk, patrol) = (Party("desk"), Party("patrol"));
        var business = new LwMod.BusinessSpeakers(null, leaderSquads: ["desk"]);

        Assert.True(LwMod.DoesBusiness(world, Join(desk, leads: true), business));
        Assert.False(LwMod.DoesBusiness(world, Join(desk, leads: false), business));       // only the desk's leader does the business
        Assert.False(LwMod.DoesBusiness(world, Join(patrol, leads: true), business));
        var members = new LwMod.BusinessSpeakers(null, memberSquads: ["desk"]);
        Assert.True(LwMod.DoesBusiness(world, Join(desk, leads: false), members));
        Assert.False(LwMod.DoesBusiness(world, Join(patrol, leads: false), members));
    }
}

using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F3: a visit to the squad's base (Prayer Day, the tax man, tribute, traders) is a campaign too, only not a hostile one.</summary>
public sealed class WarNewsWorldTests
{
    [Theory]
    [InlineData(false, 0, 1, false)]     // visitors on the way to the base
    [InlineData(true, 0, 1, true)]       // an assault on it
    [InlineData(true, 2, 1, false)]      // over
    [InlineData(true, 0, 0, false)]      // aimed at someone else's town
    public void Only_a_hostile_campaign_is_word_of_an_attack_on_the_base(bool hostile, int phase, int playerTown, bool warned)
    {
        var campaign = W.Rec("campaign", FcsRecordType.FactionCampaign, "Fixture campaign");
        campaign.Bools["is hostile"] = hostile;
        var data = W.Data([campaign]);
        var war = new WarManager { Faction = W.Bandits };
        war.Actives.Add(new CampaignInstance
        {
            Faction = W.Bandits, Id = 0, CampaignId = campaign.StringId, Phase = phase, Target = new CampaignTown { Site = playerTown > 0 ? -1 : 0, PlayerTown = playerTown },
        });
        var population = new PopulationSystem(data);
        typeof(PopulationSystem).GetField("_wars", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(population, new[] { war });
        Assert.Equal(warned, WarNews.AtWar(population, data, data.Factions[W.Bandits].Name, player: true));
    }
}

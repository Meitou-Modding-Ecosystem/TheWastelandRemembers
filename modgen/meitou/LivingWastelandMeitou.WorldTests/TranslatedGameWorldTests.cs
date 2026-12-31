using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>
/// Meitou #3465 (2026-12-23), a Spanish game: a translation renames the records, the game keeps the English name beside it
/// (GameRecord.BaseName), and our rules and data know everyone by the English one.
/// </summary>
[Collection("settings")]
public sealed class TranslatedGameWorldTests
{
    static PopulationData Spanish()
    {
        var market = W.Rec("market-es", FcsRecordType.Town, "Translated Market");
        market.Ints["type"] = 2;
        market.References["faction"] = [new("60-t", 0, 0, 0)];
        var vagrant = W.Rec("vagrant-es", FcsRecordType.Character, "Starving Vagrant");
        var file = new FcsFile();
        file.Records.AddRange([W.Rec("204-gamedata.base", FcsRecordType.Faction, "Nameless"), W.Rec("60-t", FcsRecordType.Faction, "Dust Bandits"),
            market, vagrant]);
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        var translate = typeof(GameRecord).GetMethod("Translate", BindingFlags.Instance | BindingFlags.NonPublic)!;
        translate.Invoke(db.Find("60-t"), ["Bandidos de la Polvareda"]);
        translate.Invoke(db.Find("market-es"), ["Mercado Traducido"]);
        translate.Invoke(db.Find("vagrant-es"), ["Vagabundo Hambriento"]);
        return PopulationData.Create(db, [new TownPlacement("market-placement", "market-es", new Vector3(0, 150, 0), null)]);
    }

    [Fact]
    public void A_translated_faction_is_still_at_war_and_its_people_can_still_be_won_over()
    {
        var data = Spanish();
        LwMod.ReadEnglishNames(data);
        Assert.Equal("Bandidos de la Polvareda", data.Factions[W.Bandits].Name);
        var war = new WarManager { Faction = W.Bandits };
        war.Actives.Add(new CampaignInstance { Faction = W.Bandits, Id = 0, CampaignId = "raid", Phase = 0, Target = new CampaignTown { Site = 0, PlayerTown = 0 } });
        var population = new PopulationSystem(data);
        typeof(PopulationSystem).GetField("_wars", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(population, new[] { war });
        Assert.True(WarNews.AtWar(population, data, "Dust Bandits", player: false));
        Assert.True(WarNews.AttackedBy(population, data, "Dust Bandits", "Translated Market"));
        Assert.False(WarNews.AtWar(population, data, "Shek Kingdom", player: false));
        Assert.True(RivalsSystem.CanRecruitFrom(data.Factions[W.Bandits].Name));
        Assert.False(RivalsSystem.CanRecruitFrom("Reino Shek"));
    }

    [Fact]
    public void A_translated_town_and_a_translated_vagrant_are_known_by_what_they_are()
    {
        var data = Spanish();
        LwMod.ReadEnglishNames(data);
        using var world = W.World();
        LwState.Register(world, new LwState { Data = data });
        var beyond = W.Spawn(world, "Beyond", W.Bandits, new Vector3(0, 150, 200 * CampRules.Km));
        world.RunTicks(1);
        Assert.Equal(2, LwMod.TownRing(world, beyond, "Translated Market"));       // 0 when no such town is found: everything would be "near"
        Assert.True(TownHeatSite.Named(data.Sites[0], "Translated Market"));
        Assert.True(TownHeatSite.Named(data.Sites[0], "Mercado Traducido"));

        world.Characters.Cold(beyond.Slot)!.RecordId = "vagrant-es";
        Assert.False(LwMod.MayOfferWork(world, beyond));
        Assert.Equal("Starving Vagrant", LwMod.RecordNameOf(world, beyond));
    }
}

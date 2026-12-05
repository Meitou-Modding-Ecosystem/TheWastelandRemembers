using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Xunit;

[Collection("settings")]
public sealed class AlmsWorldTests
{
    [Theory]
    [InlineData(0, 100, 0, 1)]
    [InlineData(0, 500, 0, 4)]
    [InlineData(38.5f, 500, 1, 40)]
    [InlineData(40, 500, 2, 40)]
    [InlineData(55, 100, 2, 55)]
    [InlineData(-80, 100, 3, -80)]
    public void A_donation_matches_its_offer_and_has_its_own_history(float before, int cats, int quote, float after)
    {
        var settings = LwMod.Settings;
        bool old = settings.Alms;
        try
        {
            settings.Alms = true;
            var data = W.Data([W.Rec("f-holy", FcsRecordType.Faction, "The Holy Nation")]);
            var deeds = new LwDeedsSystem([], data);
            using var world = W.World(new LwSystem(null, null, data), deeds);
            int faction = data.FactionIndex("f-holy");
            var asker = W.Spawn(world, "Townsfolk", faction, Vector3.Zero);
            world.RunTicks(2);
            data.Relations.Add(faction, W.Player, before);

            Assert.Equal(quote, (int)LwMod.QuoteAlms(world, asker, cats, 40));
            Assert.Equal(before, data.Relations.Get(faction, W.Player));
            LwMod.GiveAlms(world, asker, cats, 40);

            Assert.Equal(after, data.Relations.Get(faction, W.Player));
            Assert.Equal(cats, deeds.Deeds.Record.CrewStat("alms"));
            Assert.Equal($"The squad donated {cats} cats to the Holy Nation.", Assert.Single(deeds.Deeds.Record.History).Text);

            data.Relations.Add(faction, W.Player, 39 - after);
            LwMod.Favour(world, asker, 2, 40);
            Assert.Equal(40, data.Relations.Get(faction, W.Player));
            Assert.Equal("Enough jobs done for the Holy Nation: they count the squad as friends.", deeds.Deeds.Record.History[^1].Text);
        }
        finally { settings.Alms = old; }
    }
}

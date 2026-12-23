using System.Numerics;
using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>A play test (2026-12-20): every town talked of slavers taking Rennik Salt, the Atlas showed the news, and he was not on the
/// People list. One news line repeated by many people counts as one rumour, and a person needs two. Heard news that names
/// someone now makes them known.</summary>
[Collection("settings")]
public sealed class AtlasNewsPeopleWorldTests
{
    [Fact]
    public void Heard_news_that_names_an_outlaw_puts_them_on_the_people_list()
    {
        var settings = LwMod.Settings;
        var old = (settings.Atlas, settings.LighterChecks);
        var before = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits);
        try
        {
            settings.Atlas = true;
            settings.LighterChecks = false;
            var atlas = new AtlasSystem(new AtlasTable(People: new()
            {
                ["Rennik Salt"] = new(Epithet: "a roaming dust boss", Outlaw: true),
                ["Brin Salt"] = new(Epithet: "his daughter", Outlaw: true),
            }), null, null);
            var news = new NewsSystem(null);
            using var world = W.World(atlas, news);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            world.RunTicks(80);
            Assert.DoesNotContain("Rennik Salt", RecordHost.AtlasList);

            news.ReportOutlawCustody(world, "rennik-record", new Vector3(50, 0, 50), OutlawHold.Enslaved, "Slavers took Rennik Salt in chains");
            world.RunTicks(200);

            Assert.Contains("Slavers took Rennik Salt in chains", RecordHost.AtlasList);
            Assert.Contains("@@w:Rennik Salt|Rennik Salt, a roaming dust boss", RecordHost.AtlasList);
            Assert.DoesNotContain("@@w:Brin Salt", RecordHost.AtlasList);
        }
        finally
        {
            (settings.Atlas, settings.LighterChecks) = old;
            (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits) = before;
        }
    }
}

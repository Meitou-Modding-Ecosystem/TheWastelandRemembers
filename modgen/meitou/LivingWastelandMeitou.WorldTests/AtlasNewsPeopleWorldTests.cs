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

    /// <summary>The owner asked in the Hub, was told about Pyke Ludlow, and found no page (2026-12-31).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_answer_that_names_somebody_gives_them_a_page(bool hidden)
    {
        var settings = LwMod.Settings;
        var old = (settings.Atlas, settings.LighterChecks, settings.AskForNews);
        var before = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits);
        try
        {
            (settings.Atlas, settings.LighterChecks, settings.AskForNews) = (true, false, true);
            const string Known = "Pyke Ludlow took a real beating recently.";
            var atlas = new AtlasSystem(new AtlasTable(People: new()
            {
                ["Pyke Ludlow"] = new(Epithet: "a killer of slavers", Outlaw: true, Hidden: hidden),
                ["Esme Ludlow"] = new(Epithet: "Pyke's sister", Outlaw: true),
            }), null, null);
            var news = new NewsSystem(null);
            using var world = W.World(atlas, news);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var local = W.Spawn(world, "Drifter", W.Bandits, new Vector3(30, 0, 0));
            atlas.HeardAnswer(Known, Vector3.Zero, world.GameHours);
            world.RunTicks(80);
            if (hidden) Assert.DoesNotContain("@@w:Pyke Ludlow|Pyke Ludlow, a killer", RecordHost.AtlasList);
            else
            {
                Assert.Contains("@@w:Pyke Ludlow|Pyke Ludlow, a killer of slavers", RecordHost.AtlasList);
                Assert.Contains(Known, RecordHost.AtlasPages["w:Pyke Ludlow"]);
            }
            Assert.DoesNotContain("@@w:Esme Ludlow", RecordHost.AtlasList);

            // and through the question itself
            news.ReportOutlawCustody(world, "esme-record", new Vector3(50, 0, 50), OutlawHold.Enslaved, "Slavers took Esme Ludlow in chains");
            news.AnswerAsk(world, local);
            world.RunTicks(80);
            Assert.Contains("@@w:Esme Ludlow", RecordHost.AtlasList);
            Assert.Contains("Slavers took Esme Ludlow in chains", RecordHost.AtlasPages["w:Esme Ludlow"]);
        }
        finally
        {
            (settings.Atlas, settings.LighterChecks, settings.AskForNews) = old;
            (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits) = before;
        }
    }
}

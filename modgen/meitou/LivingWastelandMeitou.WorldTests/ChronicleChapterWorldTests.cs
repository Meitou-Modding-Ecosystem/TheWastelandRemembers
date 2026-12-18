using System.Numerics;
using LivingWasteland.MeitouMod;
using Xunit;

[Collection("settings")]
public sealed class ChronicleChapterWorldTests
{
    [Fact]
    public void The_chronicle_includes_kindness_and_defeated_outlaws_from_the_current_world()
    {
        var settings = LwMod.Settings;
        var before = (settings.ChronicleChapters, settings.KindnessRemembered);
        try
        {
            settings.ChronicleChapters = settings.KindnessRemembered = true;
            var deeds = new LwDeedsSystem([], null);
            var camps = new OutlawCampsSystem([new CampCode(0, "Bram of the Dunes", "bram", "camp", [])], null, null);
            using var world = W.World(camps, deeds);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            deeds.Deeds.Kindness.Add(new KindnessDeed(1, KindnessKind.Saved, "Hollin", "hollin", "Drifters", "Squin",
                "Leaf", 20, default, Critical: true, Named: true));
            deeds.Deeds.Kindness.SetHome(1, new KindnessHome("The Hub", 100, 100, 800, 55));
            deeds.Deeds.Record.Kill("Leaf", "Dust Bandits", true, "Bram of the Dunes");
            deeds.Deeds.Record.Kill("Leaf", "United Cities", true, "Unrelated trader");
            world.RunTicks(300);

            string html = StatsUi.ChronicleHtml();
            Assert.Contains("<h2>Kindness remembered</h2>", html);
            Assert.Contains("Leaf saved Hollin at Squin.", html);
            Assert.Contains("Hollin settled near The Hub.", html);
            Assert.Contains("<h2>Named outlaws</h2><div class=\"lines\">Bram of the Dunes was killed.</div>", html);

            var emptyDeeds = new LwDeedsSystem([], null);
            using var next = W.World(emptyDeeds);
            next.RunTicks(300);
            Assert.DoesNotContain("<h2>Kindness remembered</h2>", StatsUi.ChronicleHtml());
            Assert.DoesNotContain("<h2>Named outlaws</h2>", StatsUi.ChronicleHtml());
        }
        finally { (settings.ChronicleChapters, settings.KindnessRemembered) = before; }
    }

    [Fact]
    public void The_export_includes_live_and_fallen_chapters_and_actual_title_progress()
    {
        var setting = typeof(LwSettings).GetProperty("ChronicleChapters");
        var old = setting?.GetValue(LwMod.Settings);
        try
        {
            setting?.SetValue(LwMod.Settings, true);
            var deeds = new LwDeedsSystem([
                new TitleRule("near", "the Seasoned", "member", "kills", null, null, 3),
                new TitleRule("far", "the Bonepicker", "member", "kills", null, null, 20),
                new TitleRule("shared", "the Headtakers", "squad", "leaders", null, null, 5),
            ], null);
            using var world = W.World(deeds);
            W.Spawn(world, "Leaf & Friends", W.Player, Vector3.Zero);
            deeds.Deeds.Record.Member("Leaf & Friends").Kills = 2;
            deeds.Deeds.Record.Member("Hollin").Kills = 1;
            deeds.Deeds.Record.Member("Hollin").LeadersKilled = 1;
            deeds.Deeds.Record.Died("Hollin", 20, "the wilds", null, null, null);
            world.RunTicks(300);
            string html = StatsUi.ChronicleHtml();
            Assert.Contains("<h2>Leaf &amp; Friends</h2>", html);
            Assert.Contains("<h2>Hollin</h2>", html);
            Assert.Contains("the Seasoned (2 of 3)", html);
            Assert.Contains("the Headtakers (1 of 5)", html);
            Assert.Contains("Fell in the wilds", html);
            Assert.DoesNotContain("the Bonepicker (2 of 20)", html);
        }
        finally
        {
            if (old is not null) setting?.SetValue(LwMod.Settings, old);
        }
    }
}

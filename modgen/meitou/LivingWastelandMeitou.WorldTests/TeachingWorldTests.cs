using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Xunit;

// Apprenticeship in the squad's record (TeachingLink.cs, WastelandApi version 8) and its masters in the towns' talk (MastersLink.cs).
[Collection("settings")]
public class TeachingWorldTests
{
    [Theory]
    [InlineData("Crossbow Smith", "crossbow smithing")]   // Apprenticeship's skill-screen names
    [InlineData("Engineer", "engineering")]
    [InlineData("Bow Smith", "bow smithing")]             // older Apprenticeship builds
    [InlineData("Engineering", "engineering")]
    [InlineData("Weapon Smith", "weapon smithing")]
    [InlineData("Katanas", "katanas")]
    public void Skill_names_read_as_subjects(string skill, string subject)
    {
        Assert.Equal(subject, TeachingFeed.Subject(skill));
        Assert.Equal(subject, MastersLink.Subjects([skill], "and"));
    }

    [Fact]
    public void Skill_notices_use_the_skill_screen_names()
    {
        Assert.Equal("Crossbow Smith", Notices.SkillNames[Meitou.Data.Gameplay.Bodies.StatsEnumerated.SmithingBow]);
        Assert.Equal("Engineer", Notices.SkillNames[Meitou.Data.Gameplay.Bodies.StatsEnumerated.Engineering]);
    }

    [Fact]
    public void A_master_of_several_new_named_skills_reads_as_a_list() =>
        Assert.Equal("crossbow smithing, engineering and melee defence", MastersLink.Subjects(["Crossbow Smith", "Engineer", "Melee Defence"], "and"));

    [SkippableFact]
    public void Teaching_reported_by_lasting_id_fills_the_record_and_its_titles()
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        var teacher = new TitleRule("teacher", "the Teacher", "member", "hours:teaching", null, null, 1);
        var mentor = new TitleRule("mentor", "the Mentor", "member", "apprentices", null, null, 1);
        var pupil = new TitleRule("masterspupil", "the Master's Pupil", "member", "master_lessons", null, null, 1);
        var deeds = new LwDeedsSystem([teacher, mentor, pupil], null);
        using var world = W.World(deeds);
        var leaf = W.Spawn(world, "Leaf", W.Player, default);
        var ruka = W.Spawn(world, "Ruka", W.Player, Vector3.UnitX * 5);
        var stranger = W.Spawn(world, "Visitor", W.Bandits, Vector3.UnitX * 10);
        world.RunTicks(2);
        ulong l = LastingActors.Grant(world, leaf), r = LastingActors.Grant(world, ruka), s = LastingActors.Grant(world, stranger);

        Assert.True(WastelandApi.Teaching(l, r, "Weapon Smith", 1800, "test"));
        Assert.True(WastelandApi.Teaching(l, s, "Weapon Smith", 1800, "test"));     // not a squadmate: dropped
        Assert.True(WastelandApi.Teaching(l, r, "Weapon Smith", 99999, "test"));    // more than an hour in one go: dropped
        Assert.False(WastelandApi.Teaching(l, 0, "Weapon Smith", 1800, "test"));
        world.RunTicks(31);
        var record = deeds.Deeds.Record;
        Assert.Equal(1800, record.Member("Leaf").SecondsOf("teaching"), 3);
        Assert.Equal(1800, record.Member("Ruka").SecondsOf("learning"), 3);
        Assert.False(record.Holds("Leaf", teacher.Id));
        WastelandApi.Teaching(l, r, "Weapon Smith", 1800, "test");
        world.RunTicks(31);
        Assert.True(record.Holds("Leaf", teacher.Id));

        Assert.True(WastelandApi.Graduated(l, r, "Weapon Smith", "test"));
        Assert.True(WastelandApi.MasterLesson(r, "Old Ashwright", "Armour Smith", "Catun", "test"));
        Assert.False(WastelandApi.MasterLesson(r, " ", "Armour Smith", "Catun", "test"));
        world.RunTicks(31);
        Assert.Equal(1, record.Member("Leaf").Apprentices);
        Assert.Equal(1, record.Member("Ruka").MasterLessons);
        Assert.True(record.Holds("Leaf", mentor.Id));
        Assert.True(record.Holds("Ruka", pupil.Id));
        Assert.Contains(record.History, h => h.Text == "Ruka learned all the weapon smithing Leaf could teach.");
        Assert.Contains(record.History, h => h.Text.StartsWith("Ruka took a lesson in armour smithing from Old Ashwright", StringComparison.Ordinal));
    }

    [Fact]
    public void Apprentices_and_master_lessons_survive_a_save()
    {
        var saved = new LwDeedsSystem([], null);
        saved.Deeds.Record.Graduated("Leaf");
        saved.Deeds.Record.Graduated("Leaf");
        saved.Deeds.Record.TookMasterLesson("Ruka");
        var bytes = Save(saved);
        var restored = new LwDeedsSystem([], null);
        Load(restored, bytes);
        Assert.Equal(2, restored.Deeds.Record.Member("Leaf").Apprentices);
        Assert.Equal(1, restored.Deeds.Record.Member("Ruka").MasterLessons);
        Assert.Equal(0, restored.Deeds.Record.Member("Ruka").Apprentices);
    }

    [Fact]
    public void Masters_are_talked_of_only_once_in_the_game_and_alive()
    {
        var keep = MastersLink.Rows;
        bool news = LwMod.Settings.OtherModsNews;
        try
        {
            LwMod.Settings.OtherModsNews = true;
            var town = W.Rec("t-catun", FcsRecordType.Town, "Catun");
            var data = W.Data([town], [new TownPlacement("i-catun", town.StringId, new Vector3(4000, 150, 0), null)]);
            var system = new NewsSystem(data);
            var atlas = new AtlasSystem(new AtlasTable(), null, data);
            using var world = W.World(system, atlas);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            world.RunTicks(2);

            var row = new Dictionary<string, object>
            {
                ["Id"] = "smith", ["Name"] = "Old Ashwright", ["Skills"] = "Weapon Smith, Armour Smith", ["Region"] = "The Ashlands",
                ["Place"] = "Catun", ["InGame"] = false, ["Alive"] = true, ["Settled"] = true,
            };
            MastersLink.Rows = () => [row];
            for (int d = 0; d < 6; d++) { world.GameHours = 24 * (100 + d); MastersLink.Gossip(world, system); }
            Assert.Equal(0, Rumours(system));
            Assert.False(People(atlas).Contains("Old Ashwright"));

            row["InGame"] = true;
            row["Alive"] = false;
            for (int d = 0; d < 6; d++) { world.GameHours = 24 * (110 + d); MastersLink.Gossip(world, system); }
            Assert.Equal(0, Rumours(system));

            row["Alive"] = true;
            for (int d = 0; d < 5; d++)
            {
                world.GameHours = 24 * (120 + d);
                MastersLink.Gossip(world, system);
                MastersLink.Gossip(world, system);          // twice the same day: told once
            }
            Assert.Equal(1, Rumours(system));
            Assert.True(People(atlas).Contains("Old Ashwright"));

            MastersLink.Rows = () => throw new InvalidOperationException("boom");
            Assert.Empty(MastersLink.Read());
        }
        finally
        {
            MastersLink.Rows = keep;
            LwMod.Settings.OtherModsNews = news;
        }
    }

    [Fact]
    public void A_master_rumour_reads_well()
    {
        var m = new MastersLink.Master("smith", "Old Ashwright", ["Weapon Smith", "Armour Smith"], "The Ashlands", "Cat-Lon's Exile", true, true, false);
        Assert.Equal("They say Old Ashwright out at Cat-Lon's Exile can teach weapon smithing or armour smithing better than anyone living. Costs a fortune, mind.",
            MastersLink.Rumour(m, 0));
        Assert.Equal("master of weapon smithing and armour smithing", MastersLink.Person(m).Epithet);
        Assert.Contains("in the Ashlands", MastersLink.Rumour(m, 10));
    }

    static int Rumours(NewsSystem news)
    {
        var board = (NewsBoard)typeof(NewsSystem).GetField("board", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(news)!;
        return board.Items.Count(i => i.Source == MastersLink.Source);
    }

    static ICollection<string> People(AtlasSystem atlas) =>
        ((System.Collections.IDictionary)typeof(AtlasSystem).GetField("people", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(atlas)!)
            .Keys.Cast<string>().ToList();

    static byte[] Save(Meitou.Modding.IModSaveData system)
    {
        using var stream = new MemoryStream();
        system.Write(stream);
        return stream.ToArray();
    }

    static void Load(Meitou.Modding.IModSaveData system, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        system.Read(stream);
    }
}

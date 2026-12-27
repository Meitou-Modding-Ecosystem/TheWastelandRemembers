using System.Linq;
using LivingWasteland.MeitouMod;
using Xunit;
using static LivingWasteland.MeitouMod.NicknameRules;

public sealed class NicknameRulesTests
{
    static Mate M(string key, Voice race = Voice.Human) => new(key, race, false, false, 0, 0, 0, 0, 0, 0, 0, 0, 1);
    static string? Name(Mate mate, Mate? speaker = null, params Mate[] others) =>
        For(mate, speaker ?? M("speaker"), [mate, speaker ?? M("speaker"), .. others]);

    [Fact]
    public void Names_come_from_what_happened_to_them()
    {
        var m = M("ruka");
        Assert.Null(Name(m));
        Assert.Equal("Spare Parts", Name(m with { RobotArms = 2, RobotLegs = 2, Downed = 20 }));
        Assert.Equal("Tinhand", Name(m with { RobotArms = 1, RobotLegs = 1 }));
        Assert.Equal("Clank", Name(m with { RobotLegs = 1 }));
        Assert.Equal("Hopper", Name(m with { LegStumps = 1 }));
        Assert.Null(Name(m with { LegStumps = 2 }));
        Assert.Equal("Kipper", Name(m with { Downed = 6 }));
        Assert.Null(Name(m with { Downed = 5 }));
        Assert.Equal("Garru", Name(m with { Carrying = 400 }));
        Assert.Equal("Jailbird", Name(m with { Cell = 3000 }));
        Assert.Equal("Sticky Fingers", Name(m with { Caught = 3 }));
        Assert.Equal("Bedsore", Name(m with { Abed = 6000 }));
        Assert.Null(Name(M("bot", Voice.Skeleton) with { RobotArms = 2, RobotLegs = 2, Abed = 6000 }));
    }

    [Fact]
    public void Only_the_one_it_happened_to_most_is_called_it()
    {
        var m = M("ruka") with { Downed = 9 };
        Assert.Equal("Kipper", Name(m, null, M("beep") with { Downed = 8 }));
        Assert.Null(Name(m, null, M("beep") with { Downed = 9 }));
        Assert.Null(Name(m, null, M("beep") with { Downed = 12 }));
    }

    [Fact]
    public void Some_names_belong_to_one_people()
    {
        Mate shek = M("shek", Voice.Shek), hiver = M("hiver", Voice.Hive) with { Drone = true }, bot = M("bot", Voice.Skeleton), boss = M("boss") with { Leader = true };
        Assert.Equal("Kneeler", Name(shek with { Downed = 6 }, M("other", Voice.Shek)));
        Assert.Equal("Kipper", Name(shek with { Downed = 6 }, hiver));
        Assert.Equal("Mayfly", Name(M("ruka"), bot));
        Assert.Null(Name(shek, bot));
        Assert.Equal("New Queen", Name(boss, hiver));
        Assert.Null(Name(boss, hiver with { Drone = false }));
        Assert.Null(Name(M("ruka"), hiver));
        Assert.Equal("Bug", Name(hiver with { Fights = 0 }, shek));
        Assert.Null(Name(hiver, shek));                                  // seen to fight
        Assert.Null(Name(hiver with { Fights = 0 }, M("ruka")));
    }

    [Fact]
    public void Every_line_says_the_name_and_nobody_feeds_a_skeleton()
    {
        foreach (var (name, lines) in Firsts)
        {
            Assert.True(lines.Length is 1 or 4, name);
            Assert.All(lines, l => Assert.Contains(name == "Clank" ? "lank" : name, l));
        }
        foreach (var speaker in System.Enum.GetValues<Voice>())
            for (ulong roll = 0; roll < 40; roll++)
            {
                Assert.Contains("Garru", Later("Garru", speaker, Voice.Human, roll));
                string toBot = Later("Garru", speaker, Voice.Skeleton, roll);
                Assert.DoesNotContain(new[] { "food", "drink", "Eat", "eat," }, toBot.Contains);
                Assert.NotEmpty(Answer(speaker, roll));
            }
    }

    [Fact]
    public void The_same_line_never_comes_twice_running()
    {
        foreach (var speaker in System.Enum.GetValues<Voice>())
        {
            var said = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 30; i++) said.Add(Later("Garru", speaker, Voice.Skeleton, 7, said.TakeLast(3).ToList()));     // the worst roll there is
            for (int i = 1; i < said.Count; i++) Assert.DoesNotContain(said[i], said.Skip(System.Math.Max(0, i - 3)).Take(System.Math.Min(3, i)));
        }
    }
}

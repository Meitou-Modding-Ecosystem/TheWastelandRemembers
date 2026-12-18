using LivingWasteland.MeitouMod;
using Xunit;

public class LogTallyTests
{
    [Fact]
    public void One_line_a_day_with_the_counts()
    {
        Assert.Null(LogTally.Day(10));
        LogTally.Count("kill: Bo killed X (Dust Bandits)");
        LogTally.Count("kill: Bo killed Y (Dust Bandits)");
        LogTally.Count("crier: had nothing to say in Squin");
        LogTally.Count("victory line: Bo is alone, says nothing");
        LogTally.Count("victory line: Bo spoke over X");
        LogTally.Add("bar lines");
        Assert.Null(LogTally.Day(20));
        Assert.Equal("summary of day 0: kills 2, crier silent 1, victory lines 1, bar lines 1", LogTally.Day(25));
        Assert.Equal("summary of day 1: nothing logged", LogTally.Day(49));
    }

    [Fact]
    public void A_conversation_we_start_is_logged_by_its_root_and_counted()
    {
        string line = LogTally.SaidLine(["ds_a", "", "ds_c"], 2, "Takao", "Wick");
        Assert.Equal("said ds_c by Takao to Wick", line);
        Assert.Equal("said #1 by someone to someone", LogTally.SaidLine(["ds_a", ""], 1, null, null));
        Assert.Equal("said #9 by A to B", LogTally.SaidLine([], 9, "A", "B"));

        LogTally.BeginWorld(24);
        LogTally.Count(line);
        LogTally.Count(line);
        Assert.Equal("summary of day 1: conversations 2", LogTally.Day(48));
    }
}

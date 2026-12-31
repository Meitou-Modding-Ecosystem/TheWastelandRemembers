using LivingWasteland.MeitouMod;
using Xunit;

namespace LivingWastelandMeitou.Tests;

public class RaceKindTests
{
    static readonly RaceKind Prince = new(1, ["Hive Prince", "Hive Prince South Hive"], ["Hive Worker Drone", "Hive Soldier Drone South Hive"]);

    [Theory]
    [InlineData("Hive Prince", "", true)]
    [InlineData("Hive Soldier Drone South Hive", "Hive Prince South Hive", false)]     // the bench: a drone said a Prince's line
    [InlineData("Greenlander", "Shek,Hive Prince", true)]                              // the game turns to the Prince in the squad
    [InlineData("Greenlander", "Hive Prince,Hive Worker Drone", false)]                // it may turn to the drone
    [InlineData("Greenlander", "Shek", false)]
    [InlineData(null, "", false)]
    public void A_line_for_one_race_is_not_the_whole_groups(string? race, string squad, bool fits) =>
        Assert.Equal(fits, Prince.Fits(race, squad.Split(',')));
}

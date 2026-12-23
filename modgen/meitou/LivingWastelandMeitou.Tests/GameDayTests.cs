using LivingWasteland.MeitouMod;
using Xunit;

public class GameDayTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(23.99, 0)]
    [InlineData(24, 1)]
    [InlineData(34, 1)]
    [InlineData(47.99, 1)]
    [InlineData(48, 2)]
    public void Days_follow_the_game_clock(double totalHours, int day)
    {
        Assert.Equal(day, GameDay.FromHours(totalHours));
    }
}

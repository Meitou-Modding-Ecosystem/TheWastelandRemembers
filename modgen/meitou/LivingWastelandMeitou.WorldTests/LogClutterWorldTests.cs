using LivingWasteland.MeitouMod;
using Xunit;

// Log lines that filled a player's log (Meitou #3077, build cz) and the rival hold-up whose reason the log never said.
[Collection("settings")]
public sealed class LogClutterWorldTests
{
    [Fact]
    public void A_variable_set_to_the_value_it_already_has_is_not_logged()
    {
        using var world = W.World();
        var originalLog = LwMod.Log;
        bool originalSetting = LwMod.Settings.LogChanges;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            LwMod.Settings.LogChanges = true;
            var state = new LwState();
            state.Set(world, "Test friend", 1);
            state.Set(world, "Test friend", 1);
            state.Set(world, "Test friend", 1);
            Assert.Single(lines, line => line.StartsWith("Test friend:", StringComparison.Ordinal));
        }
        finally
        {
            LwMod.Log = originalLog;
            LwMod.Settings.LogChanges = originalSetting;
        }
    }

    [Fact]
    public void A_silent_crier_is_logged_once_per_town_per_day()
    {
        Assert.True(Criers.SilentFirstToday(9001, 5));
        Assert.False(Criers.SilentFirstToday(9001, 5));
        Assert.True(Criers.SilentFirstToday(9002, 5));
        Assert.True(Criers.SilentFirstToday(9001, 6));
    }

    [Fact]
    public void A_held_rival_logs_why()
    {
        static string Name(int f) => f switch { 1 => "Starving Bandits", 2 => "Hungry Bandits", _ => "no faction" };
        Assert.Equal("being carried", RivalsSystem.HoldReason(true, true, 2, 1, Name));
        Assert.Equal("the party holds captives", RivalsSystem.HoldReason(false, true, 2, 1, Name));
        Assert.Equal("in a party of another faction (Hungry Bandits, not Starving Bandits)", RivalsSystem.HoldReason(false, false, 2, 1, Name));
    }
}

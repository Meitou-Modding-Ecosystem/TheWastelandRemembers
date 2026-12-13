using System.Numerics;
using LivingWasteland.MeitouMod;
using Xunit;

// 20261213cv play test: gate guards' only business line (the drug-bust bribe) starts locked, so our talk stays on their package and waits
// only while such a line is unlocked for that guard.
public sealed class UnlockedBusinessWorldTests
{
    [Fact]
    public void Casual_talk_waits_only_while_a_locked_business_line_is_open_for_that_speaker()
    {
        using var world = W.World();
        var guard = W.Spawn(world, "Samurai Gate Guard", W.Bandits, Vector3.Zero);
        var other = W.Spawn(world, "Samurai Gate Guard", W.Bandits, Vector3.UnitX * 10);
        var lines = new HashSet<string>(StringComparer.Ordinal) { "bribe", "thanks" };

        Assert.Equal(0, LwMod.UnlockedBusiness(world, guard, lines));             // never touched: locked as written

        var cold = world.Characters.Cold(guard.Slot)!;
        cold.DialogueLocks = new(StringComparer.Ordinal) { ["bribe"] = false, ["thanks"] = true, ["unrelated"] = false };
        Assert.Equal(1, LwMod.UnlockedBusiness(world, guard, lines));             // the bust opened the bribe for this guard
        Assert.Equal(0, LwMod.UnlockedBusiness(world, other, lines));             // not for the guard beside him

        cold.DialogueLocks["bribe"] = true;                                        // said and locked again
        Assert.Equal(0, LwMod.UnlockedBusiness(world, guard, lines));
        Assert.Equal(0, LwMod.UnlockedBusiness(world, guard, new HashSet<string>()));
    }
}

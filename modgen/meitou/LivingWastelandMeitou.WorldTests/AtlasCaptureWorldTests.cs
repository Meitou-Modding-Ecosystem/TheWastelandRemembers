using System.Numerics;
using LivingWasteland.MeitouMod;
using Xunit;

[Collection("settings")]
public sealed class AtlasCaptureWorldTests
{
    // play test 2026-12-05: Rennik Salt, brought in by the squad, read only "Now: in chains."
    [Theory]
    [InlineData(true, "taken by your squad, in chains")]
    [InlineData(false, "in chains")]
    public void A_captured_outlaw_says_who_took_them(bool byPlayer, string fate)
    {
        var settings = LwMod.Settings;
        var before = (settings.Atlas, RecordHost.AtlasPages);
        try
        {
            settings.Atlas = true;
            var atlas = new AtlasSystem(new AtlasTable(People: new() { ["Salt"] = new(Id: "named-salt", Epithet: "a dust boss", Outlaw: true) }), null, null);
            using var world = W.World(atlas);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var actor = W.Spawn(world, "Salt", W.Bandits, Vector3.UnitX * 50);
            world.Characters.Cold(actor.Slot)!.RecordId = "named-salt";
            world.Uniques.Bind("named-salt", actor);
            world.RunTicks(160);
            world.Uniques.Captured("named-salt", byPlayer);
            var held = typeof(Meitou.Simulation.CharacterCold).GetProperty("InSomething")!;
            held.SetValue(world.Characters.Cold(actor.Slot), Meitou.Simulation.Locks.HeldState.Imprisoned);   // in the cage, not only called so (F2)
            world.RunTicks(160);
            string page = RecordHost.AtlasPages["w:Salt"];
            Assert.Contains("Now: " + fate + ".", page);
            if (!byPlayer) Assert.DoesNotContain("taken by your squad", page);
            held.SetValue(world.Characters.Cold(actor.Slot), Meitou.Simulation.Locks.HeldState.None);
            world.RunTicks(160);
            Assert.DoesNotContain("in chains", RecordHost.AtlasPages["w:Salt"]);
        }
        finally { (settings.Atlas, RecordHost.AtlasPages) = before; }
    }
}

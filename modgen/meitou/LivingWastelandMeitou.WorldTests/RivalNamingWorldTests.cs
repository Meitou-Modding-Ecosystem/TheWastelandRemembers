using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
public sealed class RivalNamingWorldTests
{
    [Fact]
    public void Dead_rivals_keep_their_names_reserved_even_after_loading()
    {
        var rivals = new RivalsSystem(null);
        using var save = new MemoryStream();
        var names = new List<string>();

        for (int i = 0; i < 3; i++)
        {
            if (i == 2)
            {
                rivals = new RivalsSystem(null);
                save.Position = 0;
                rivals.Read(save);
            }

            using var world = W.World(rivals);
            var player = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var enemy = W.Spawn(world, "Dust Bandit", W.Bandits, new Vector3(10, 0, 0));
            var candidate = world.Characters.Cold(enemy.Slot)!;
            typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(candidate.Medical, true);
            rivals.Hit(world, W.Hit(world, player, enemy), candidate, world.Characters.Cold(player.Slot), "Leaf", leader: false);
            rivals.FightEnded(world, won: true);

            Assert.EndsWith(" Twice-Born", candidate.Name);
            names.Add(candidate.Name);
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(candidate.Medical, true);
            world.RunTicks(350);
            Assert.Empty(rivals.Told());

            if (i == 1) rivals.Write(save);
        }

        Assert.Equal(3, names.Distinct().Count());
    }
}

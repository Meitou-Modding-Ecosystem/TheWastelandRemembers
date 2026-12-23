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

            Assert.NotEqual("Dust Bandit", candidate.Name);
            names.Add(candidate.Name);
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(candidate.Medical, true);
            world.RunTicks(350);
            Assert.Empty(rivals.Told());

            if (i == 1) rivals.Write(save);
        }

        Assert.Equal(3, names.Distinct().Count());
    }

    // Jame (Discord, 2026-12-20): every rival having an epithet "sounded like a Skyrim character was gunning for me". The owner (2026-12-22):
    // keep it for a few.
    [Fact]
    public void Most_rivals_go_by_a_plain_name_and_a_few_keep_the_one_people_gave_them()
    {
        var names = new List<string>();
        for (int seed = 0; seed < 120; seed++)
        {
            var rivals = new RivalsSystem(null);
            using var world = W.World(rivals);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            names.Add(Make(world, rivals, $"Bandit{seed}"));
        }

        int big = names.Count(RivalRules.HasEpithet);
        if (!LastingActors.Available) { Assert.Equal(names.Count, big); return; }     // found again by name alone there, so it has to be theirs
        Assert.InRange(big, 3, 25);
        Assert.All(names.Where(n => !RivalRules.HasEpithet(n)), n => Assert.DoesNotContain(' ', n));
    }

    // a squadmate called Pike and a rival called Pike would be one person in History
    [Fact]
    public void A_rival_never_takes_a_squadmates_name()
    {
        var first = new RivalsSystem(null);
        string would;
        using (var world = W.World(first))
        {
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            would = Make(world, first, "Dust Bandit").Split(' ')[0];
        }
        var rivals = new RivalsSystem(null);
        using var again = W.World(rivals);
        W.Spawn(again, would, W.Player, Vector3.Zero);
        Assert.NotEqual(would, Make(again, rivals, "Dust Bandit").Split(' ')[0]);
    }

    // the plain name can be a stranger's: killing them isn't settling the grudge
    [Fact]
    public void A_namesakes_death_is_not_the_rivals()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var fitch = W.Spawn(world, "Fitch", W.Bandits, new Vector3(500, 150, 0));
        rivals.Read(W.SavedRival("Fitch", "lost a leg to your squad", 1, 500, 0));
        world.RunTicks(421);
        var stranger = W.Spawn(world, "Fitch", W.Bandits, new Vector3(700, 150, 0));     // and this one the squad kills
        rivals.SquadKilled("Fitch", stranger);
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(world.Characters.Cold(fitch.Slot)!.Medical, true);
        world.TakeMessages();
        world.RunTicks(600);
        Assert.Contains(world.TakeMessages(), m => m.Contains("Fitch, who lost a leg to your squad, is dead, and not by your hand."));
    }

    static string Make(Meitou.Simulation.World world, RivalsSystem rivals, string foeName)
    {
        var player = world.Characters.IdOf(0);
        var enemy = W.Spawn(world, foeName, W.Bandits, new Vector3(10, 0, 0));
        var foe = world.Characters.Cold(enemy.Slot)!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(foe.Medical, true);
        rivals.Hit(world, W.Hit(world, player, enemy), foe, world.Characters.Cold(player.Slot), "Leaf", leader: false);
        rivals.FightEnded(world, won: true);
        Assert.NotEqual(foeName, foe.Name);
        return foe.Name;
    }
}

using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Dialogue;
using Xunit;

[Collection("settings")]
public sealed class NativeDefeatWorldTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_native_victory_uses_the_switch_for_the_side_that_won(bool squadTalk, bool enemyTalk)
    {
        var settings = LwMod.Settings;
        var previous = (settings.VictoryLines, settings.EnemyVictoryLines);
        try
        {
            (settings.VictoryLines, settings.EnemyVictoryLines) = (squadTalk, enemyTalk);
            using var world = W.World();
            var player = W.Spawn(world, "Squad member", W.Player, Vector3.Zero);
            var enemy = W.Spawn(world, "Rival squad", W.Bandits, Vector3.Zero);
            var other = W.Spawn(world, "Other fighter", W.Bandits, Vector3.Zero);
            world.RunTicks(2);
            Assert.Equal(squadTalk, LwMod.VictoryTalkAllowed(world, player, enemy));
            Assert.Equal(squadTalk && enemyTalk, LwMod.VictoryTalkAllowed(world, enemy, player));   // one switch for both from the build after dn
            Assert.True(LwMod.VictoryTalkAllowed(world, enemy, other));
        }
        finally { (settings.VictoryLines, settings.EnemyVictoryLines) = previous; }
    }

    [SkippableTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Victory_fallback_yields_to_native_dialogue_for_the_same_opponent(bool native, bool otherTarget)
    {
        if (native && typeof(World).Assembly.GetType("Meitou.Simulation.Combat.SquadDefeat") is null) throw new SkipException("can't run here: native && typeof(World).Assembly.GetType('Meitou.Simulation.Combat.SquadDefeat') is null");
        var settings = LwMod.Settings;
        var (old, log, changes) = (settings.VictoryLines, RecordHost.Log, RecordHost.LogChanges);
        var lines = new List<string>();
        try
        {
            settings.VictoryLines = true;
            RecordHost.Log = lines.Add;
            RecordHost.LogChanges = () => true;
            var data = W.Data([]);
            var tracker = new LwDeedsSystem([], data) { Talk = new DialogueSystem(data) };
            using var world = W.World(tracker);
            var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var foe = W.Spawn(world, "Raider", W.Bandits, Vector3.UnitX * 100);
            var bystander = W.Spawn(world, "Other raider", W.Bandits, Vector3.UnitX * 200);
            world.Characters.Cold(leaf.Slot)!.InCombat = true;
            world.RunTicks(31);
            var dead = world.Characters.Cold(foe.Slot)!.Medical!;
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(dead, true);
            tracker.HitResolved(world, W.Hit(world, leaf, foe) with { Source = native ? CombatHitSource.Melee : CombatHitSource.Projectile });
            if (native) world.Defer(new DialogueEvent(leaf, otherTarget ? bystander : foe, 15) { Tick = world.Tick + 1 });
            world.Characters.Cold(leaf.Slot)!.InCombat = false;
            world.RunTicks(215);

            Assert.Equal(1, tracker.Deeds.Record.Member("Leaf").FightsWon);
            Assert.Equal(native && !otherTarget ? 0 : 1, lines.Count(line => line.StartsWith("victory line:")));
        }
        finally
        {
            settings.VictoryLines = old;
            RecordHost.Log = log;
            RecordHost.LogChanges = changes;
        }
    }

    // The first beating is what a gang remembers. A dialogue without words used to note it, and the game drew its bubble, empty (Meitou #4511).
    [SkippableTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_gang_remembers_the_first_beating_whoever_got_it(bool native, bool squadWon)
    {
        if (native && typeof(World).Assembly.GetType("Meitou.Simulation.Combat.SquadDefeat") is null) throw new SkipException("can't run here: no native defeat on this Meitou");
        var data = W.Data([]);
        var tracker = new LwDeedsSystem([], data) { Talk = new DialogueSystem(data) };
        using var world = W.World(tracker);
        LwState.Register(world, new LwState());
        typeof(LwState).GetProperty(nameof(LwState.Data))!.SetValue(LwState.For(world), data);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var foe = W.Spawn(world, "Raider", W.Bandits, Vector3.UnitX * 100);
        string? key = GrudgeRules.Key(tracker.Deeds.FactionName(W.Bandits));
        Assert.NotNull(key);
        world.RunTicks(3);
        void Beat(CharacterId victor, CharacterId beaten)
        {
            if (native) world.Defer(new DialogueEvent(victor, beaten, 15) { Tick = world.Tick + 1 });
            else LwDeedsSystem.NoteGrudge(world, world.Characters.Cold(victor.Slot)!, world.Characters.Cold(beaten.Slot)!);
            world.RunTicks(3);
        }
        Beat(squadWon ? leaf : foe, squadWon ? foe : leaf);
        Assert.Equal(squadWon ? 1 : 2, LwState.For(world).Get(key));
        Beat(squadWon ? foe : leaf, squadWon ? leaf : foe);
        Assert.Equal(squadWon ? 1 : 2, LwState.For(world).Get(key));          // the first one is what they talk about
    }
}

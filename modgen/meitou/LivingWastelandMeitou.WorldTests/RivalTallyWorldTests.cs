using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;
using SimWorld = Meitou.Simulation.World;
using Phase = LivingWasteland.MeitouMod.RivalsSystem.Phase;

/// <summary>Roadmap 2.223: the rival who keeps count of what the squad cost them.</summary>
[Collection("settings")]
public sealed class RivalTallyWorldTests
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    sealed class Scene : IDisposable
    {
        readonly int talk = LwMod.Settings.Talk;
        readonly bool on = LwMod.Settings.Rivals;
        readonly Action<string> log = LwMod.Log;
        public readonly List<string> Log = [];
        public readonly RivalsSystem Rivals;
        public readonly SimWorld World;
        public readonly CharacterId Leaf, Hollin;
        public RivalsSystem.Rival R => Rivals.All[0];
        public CharacterCold Cold => World.Characters.Cold(Hollin.Slot)!;
        readonly HealthPart arm;

        public Scene()
        {
            (LwMod.Settings.Talk, LwMod.Settings.Rivals, LwMod.Log) = (100, true, Log.Add);
            var data = W.Data([W.Rec("r-Hollin", Meitou.Data.Fcs.FcsRecordType.Character, "Hollin")]);
            Rivals = new(data);
            World = W.World(new LwDeedsSystem([], data), Rivals);
            Leaf = W.Spawn(World, "Leaf", W.Player, new(0, 150, 0));
            Hollin = W.Spawn(World, "Hollin", W.Bandits, new(100, 150, 0));
            var chest = new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100) { Flesh = 90 };
            arm = new HealthPart(new BodyPartTemplate { StringId = "arm", Name = "Arm", Type = BodyPartType.Arm, CollapsePart = 4 }, 1, 100) { Flesh = 90 };
            Cold.Medical = new MedicalState([chest, arm]) { Blood = 95 };
            World.RunTicks(2);
            Kill("Bandit A");                             // before anybody is a rival
            Fight(sever: true);
            R.Told = true;
        }

        public void Kill(string name, int faction = W.Bandits)
        {
            var id = W.Spawn(World, name, faction, new(150, 150, 0));
            Rivals.FriendLost(World, id, LwDeeds.For(World)!.FactionName(faction));
        }

        public void Strike(int part = 0) => Rivals.Hit(World, W.Hit(World, Leaf, Hollin) with { Part = part }, Cold, World.Characters.Cold(Leaf.Slot), "Leaf", false);

        public void Fight(bool sever = false, Action? during = null)
        {
            if (sever) arm.Limb = LimbState.Stump;
            Strike(sever ? 1 : 0);
            during?.Invoke();
            Rivals.FightEnded(World, won: true);
        }

        public void SetOut()
        {
            typeof(RivalsSystem).GetMethod("StartCounting", Any)!.Invoke(Rivals, [World, R, Cold]);
            R.Phase = Phase.Hunting;
            World.GameHours += 80;
        }

        public string? Greeting => (string?)typeof(RivalsSystem).GetMethod("CountGreeting", Any)!.Invoke(null, [R]);
        public string Said => string.Join("\n", Log.Where(l => l.Contains(": \"")));

        public void Dispose() => (LwMod.Settings.Talk, LwMod.Settings.Rivals, LwMod.Log) = (talk, on, log);
    }

    [Fact]
    public void Fights_limbs_and_friends_are_counted_once_each_and_then_brought_up()
    {
        using var s = new Scene();
        Assert.Equal((1, 0, 1), (s.R.ArmsLost, s.R.LegsLost, s.R.FriendsLost));       // the arm and Bandit A
        s.SetOut();
        Assert.False(s.R.Counting);                                                  // beaten once
        Assert.Null(s.Greeting);
        s.Fight(during: () => { s.Kill("Bandit B"); s.Kill("Stranger", W.Player); });
        Assert.Equal((1, 2), (s.R.ArmsLost, s.R.FriendsLost));                       // the stump they came with is no new arm, and strangers aren't theirs
        Assert.DoesNotContain("That's two", s.Said);                                 // nobody's counting out loud yet
        s.SetOut();
        Assert.True(s.R.Counting);
        Assert.Contains("two beatings, an arm and two friends", string.Join("\n", s.Log));
        Assert.Contains("wo ", s.Greeting);
        s.Fight(during: () => s.Kill("Bandit C"));
        Assert.Contains("That's three! Three!", s.Said);
        s.World.GameHours += 3;
        s.Kill("Bandit D");                                                          // long after: no business of theirs
        Assert.Equal(3, s.R.FriendsLost);
    }

    [Fact]
    public void They_never_have_enough_and_say_the_new_number_after_the_fight()
    {
        using var s = new Scene();
        s.R.Counting = true;
        for (int i = 0; i < 8; i++)
        {
            s.R.Phase = Phase.Hunting;
            s.World.GameHours += 80;
            s.Fight();
            Assert.Equal("No", typeof(RivalsSystem.Rival).GetField("Quit", Any)!.GetValue(s.R)!.ToString());
        }
        s.Log.Clear();
        s.World.RunTicks(601);
        Assert.Contains("nine", s.Said.ToLowerInvariant());
    }

    [Fact]
    public void Only_one_at_a_time_keeps_count_and_it_outlasts_a_save()
    {
        using var s = new Scene();
        var all = (List<RivalsSystem.Rival>)typeof(RivalsSystem).GetField("rivals", Any)!.GetValue(s.Rivals)!;
        all.Add(new() { Slot = 1, Name = "Bram", Faction = "Bandits", Grudge = "barely survived your squad", Counting = true });
        (s.R.Returns, s.R.FriendsLost) = (4, 7);
        s.SetOut();
        Assert.False(s.R.Counting);
        all[1].Phase = Phase.Dead;
        s.SetOut();
        Assert.True(s.R.Counting);

        using var save = new MemoryStream();
        s.Rivals.Write(save);
        save.Position = 0;
        var loaded = new RivalsSystem(W.Data([]));
        loaded.Read(save);
        var back = loaded.All[0];
        Assert.Equal((1, 0, 7, true), (back.ArmsLost, back.LegsLost, back.FriendsLost, back.Counting));
    }
}

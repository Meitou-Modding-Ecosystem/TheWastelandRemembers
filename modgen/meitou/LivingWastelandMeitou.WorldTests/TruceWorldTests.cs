using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F18: a beaten band that says "not today" keeps to it, and doesn't stay the squad's friend for good.</summary>
[Collection("settings")]
public sealed class TruceWorldTests
{
    sealed class Fixture : IDisposable
    {
        public readonly World World;
        public readonly LwSystem System;
        public readonly DialogueSystem Talk;
        public readonly Squad Band;
        public readonly CharacterId Leaf, Chief;

        public Fixture(MemoryStream? saved = null, ulong chief = 0)
        {
            var data = HuntersWorldTests.Data();
            Talk = new DialogueSystem(data);
            System = new LwSystem(null, Talk, data);
            World = W.World(System, Talk);
            World.GameHours = 200;
            Leaf = W.Spawn(World, "Leaf", W.Player, new Vector3(0, 150, 0));
            for (int i = 0; saved is not null && i < 3; i++) World.Squads.NextId();          // a loaded band's squad has another number
            Band = new Squad { Id = World.Squads.NextId(), TemplateId = "band", Faction = W.Bandits };
            World.Squads.Add(Band);
            Chief = W.Spawn(World, "Chief", W.Bandits, new Vector3(300, 150, 0), squad: Band.Id);
            Band.Members.Add(Chief);
            if (saved is not null)
            {
                saved.Position = 0;
                System.Read(saved);
                Talk.Memory.Flag(World, Band.Id, Leaf, MemoryTag.TempAlly);                  // the engine keeps the friendship in its own save
            }
            World.RunTicks(2);
        }

        public bool AtPeace => Talk.Memory.HasShort(World, Band.Id, Leaf, MemoryTag.TempAlly);
        /// <summary>What the game asks before anybody defends themselves (its own test, whatever it's called in this version).</summary>
        public bool Friend => Talk.RegardsFriendly(World, Leaf.Slot, Chief.Slot);
        public void Dispose() => World.Dispose();
    }

    [SkippableFact]
    public void It_ends_when_its_time_is_up()
    {
        Skip.IfNot(Truces.Available, "this Meitou can't take a truce back");
        using var f = new Fixture();
        Assert.True(Truces.Begin(f.World, f.Chief, f.Leaf, 12, "test"));
        f.World.GameHours += 11;
        f.World.RunTicks(120);
        Assert.True(f.AtPeace);
        f.World.GameHours += 2;
        f.World.RunTicks(120);
        Assert.False(f.AtPeace);
        Assert.DoesNotContain(LwState.For(f.World).Core.Ordered(), v => v.Name.StartsWith("@truce "));
    }

    /// <summary>On the bench, 2026-12-27: five people let a bounty crew beat them down one by one. The contract that walks a crew over makes everyone in
    /// it hold the squad for a friend, and the game has nobody defend themselves against a friend.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_crew_that_attacks_is_nobodys_friend_unless_a_truce_holds(bool truce)
    {
        if (truce && !Truces.Available) return;                                                  // this Meitou can't take a truce back
        using var f = new Fixture();
        if (truce) Assert.True(Truces.Begin(f.World, f.Chief, f.Leaf, 12, "test"));
        else f.Talk.Memory.Flag(f.World, f.Band.Id, f.Leaf, MemoryTag.TempAlly);                 // what being hired leaves behind
        Assert.True(f.Friend);
        var party = new Platoon { Id = f.World.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = f.Band.TemplateId,
            Faction = W.Bandits, Position = new Vector2(300, 0), State = PlatoonState.Loaded, SquadId = f.Band.Id };
        f.World.Platoons.Add(party);
        Pursuit.Steer(f.World, party, [(0, 0)], null, null, rivalCue: false);
        Assert.Equal(truce, f.Friend);
    }

    [SkippableFact]
    public void It_ends_when_they_part_or_the_squad_strikes()
    {
        Skip.IfNot(Truces.Available, "this Meitou can't take a truce back");
        using var f = new Fixture();
        Assert.True(Truces.Begin(f.World, f.Chief, f.Leaf, 12, "test"));
        Truces.Struck(f.World, f.World.Characters.Cold(f.Chief.Slot)!);
        Assert.False(f.AtPeace);
        Assert.True(Truces.Begin(f.World, f.Chief, f.Leaf, 12, "test"));
        f.World.Characters.Next[f.Chief.Slot].Position = new Vector3(5000, 150, 0);
        global::System.Runtime.CompilerServices.Unsafe.AsRef(in f.World.Characters.Previous[f.Chief.Slot]).Position = new Vector3(5000, 150, 0);
        f.World.RunTicks(120);
        Assert.False(f.AtPeace);
    }

    [SkippableFact]
    public void It_still_ends_after_a_load()
    {
        Skip.IfNot(Truces.Available, "this Meitou can't take a truce back");
        using var saved = new MemoryStream();
        using (var f = new Fixture())
        {
            Assert.True(Truces.Begin(f.World, f.Chief, f.Leaf, 12, "test"));
            f.System.Write(saved);
        }
        using var g = new Fixture(saved);
        // both worlds give their people the same lasting ids, in the same order
        LastingActors.Grant(g.World, g.Chief);
        g.World.RunTicks(120);
        Assert.True(g.AtPeace);
        g.World.GameHours += 13;
        g.World.RunTicks(120);
        Assert.False(g.AtPeace);
    }

    // review of di: whoever spoke for the band may be dead by then, and it stayed the squad's friend for good
    [SkippableTheory]
    [InlineData("dies")]
    [InlineData("leaves")]
    public void It_ends_without_the_one_who_spoke_for_them(string chief)
    {
        Skip.IfNot(Truces.Available, "this Meitou can't take a truce back");
        using var f = new Fixture();
        var second = W.Spawn(f.World, "Second", W.Bandits, new Vector3(310, 150, 0), squad: f.Band.Id);
        f.Band.Members.Add(second);
        Assert.True(Truces.Begin(f.World, f.Chief, f.Leaf, 12, "test"));
        var loaded = new Squad { Id = f.World.Squads.NextId(), TemplateId = "band", Faction = W.Bandits };
        if (chief == "dies")
        {
            // the band goes out of sight and comes back under another number, without its chief
            f.World.Characters.Remove(f.Chief);
            f.World.Squads.Add(loaded);
            f.World.Characters.Cold(second.Slot)!.SquadId = loaded.Id;
            loaded.Members.Add(second);
            f.World.Squads.Remove(f.Band.Id);
            f.Talk.Memory.Flag(f.World, loaded.Id, f.Leaf, MemoryTag.TempAlly);
        }
        else
        {
            f.World.Squads.Add(loaded);                                       // sold to someone else's squad, say
            f.World.Characters.Cold(f.Chief.Slot)!.SquadId = loaded.Id;
        }
        f.World.RunTicks(120);
        int band = chief == "dies" ? loaded.Id : f.Band.Id;
        Assert.True(f.Talk.Memory.HasShort(f.World, band, f.Leaf, MemoryTag.TempAlly));
        f.World.GameHours += 13;
        f.World.RunTicks(120);
        Assert.False(f.Talk.Memory.HasShort(f.World, band, f.Leaf, MemoryTag.TempAlly));
        Assert.DoesNotContain(LwState.For(f.World).Core.Ordered(), v => v.Name.StartsWith("@truce "));
    }

    [Fact]
    public void Where_it_couldnt_end_there_is_none()
    {
        if (Truces.Available) return;
        using var f = new Fixture();
        Assert.False(Truces.Begin(f.World, f.Chief, f.Leaf, 12, "test"));
        Assert.False(f.AtPeace);
    }
}

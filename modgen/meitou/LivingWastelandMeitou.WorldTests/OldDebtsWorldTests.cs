using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F13 and F37: thanks from the people the squad freed, and what counts as a town.</summary>
[Collection("settings")]
public sealed class OldDebtsWorldTests
{
    static DialogueSystem Speaking()
    {
        var voice = W.Rec("r-Freed", FcsRecordType.Character, "Freed");
        var pack = W.Rec("thanks-pack", (FcsRecordType)73, "Thanks");
        var root = W.Rec("thanks-root", (FcsRecordType)18, "mem_as_love");
        var line = W.Rec("thanks-line", (FcsRecordType)19, "thanks");
        voice.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [new(root.StringId, OldDebts.ThanksEvent, 0, 0)];
        root.References["lines"] = [new(line.StringId, 0, 0, 0)];
        root.Bools["monologue"] = true;
        root.Floats["chance temporary"] = root.Floats["chance permanent"] = 100;
        line.Floats["chance temporary"] = line.Floats["chance permanent"] = 100;
        line.Strings["text0"] = "You cut my chains. I remember.";
        return new DialogueSystem(W.Data([voice, pack, root, line]), new DialogueSettings { AmbientEvents = true });
    }

    [SkippableTheory]
    [InlineData(MemoryTag.FreedMe, 60, false, true)]
    [InlineData(MemoryTag.Lifesaver, 60, false, true)]
    [InlineData(MemoryTag.Captor, 60, false, false)]        // no thanks for that
    [InlineData(MemoryTag.FreedMe, 900, false, false)]      // too far off to talk
    [InlineData(MemoryTag.FreedMe, 60, true, false)]        // not in a fight
    public void Someone_the_squad_freed_says_so_once_a_day(int tag, float away, bool fighting, bool thanks)
    {
        var talk = Speaking();
        using var world = W.World(talk);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var band = new Squad { Id = world.Squads.NextId(), Name = "Freed people", TemplateId = "test", Faction = W.Bandits };
        world.Squads.Add(band);
        int squad = band.Id;
        var freed = band.Leader = W.Spawn(world, "Freed", W.Bandits, Vector3.UnitX * away, squad: squad);
        band.Members.Add(freed);
        world.RunTicks(2);
        talk.Memory.Remember(world, squad, leaf, tag);
        world.Characters.Cold(leaf.Slot)!.InCombat = fighting;
        var debts = new OldDebts();
        debts.Look(world, talk);
        world.RunTicks(3);
        Assert.Equal(thanks, talk.PublishSpeech().Any(b => b.Speaker == freed && b.Text.StartsWith("You cut my chains")));
        if (!thanks) return;
        world.RunTicks(30 * 60);
        debts.Look(world, talk);
        world.RunTicks(3);
        Assert.DoesNotContain(talk.PublishSpeech(), b => b.Speaker == freed);   // the same squad doesn't repeat it all day
    }

    [Fact]
    public void The_helper_looks_for_old_debts_by_itself()
    {
        var talk = Speaking();
        using var world = W.World(new LwSystem(null, talk, null), talk);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var band = new Squad { Id = world.Squads.NextId(), Name = "Freed people", TemplateId = "test", Faction = W.Bandits };
        world.Squads.Add(band);
        var freed = band.Leader = W.Spawn(world, "Freed", W.Bandits, Vector3.UnitX * 60, squad: band.Id);
        band.Members.Add(freed);
        world.RunTicks(2);
        talk.Memory.Remember(world, band.Id, leaf, MemoryTag.FreedMe);
        bool said = false;
        for (int t = 0; t < 180; t++) { world.RunTicks(1); said |= talk.PublishSpeech().Any(b => b.Speaker == freed); }
        Assert.True(said);
    }

    [Fact]
    public void Whoever_was_hurt_in_a_town_remembers_it_on_coming_back()
    {
        var voice = W.Rec("r-Ruka", FcsRecordType.Character, "Ruka");
        var pack = W.Rec("scar-pack", (FcsRecordType)73, "Players");
        var root = W.Rec("scar-root", (FcsRecordType)18, "mm_scar_arm");
        var line = W.Rec("scar-line", (FcsRecordType)19, "scar");
        voice.References["dialogue package player"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [new(root.StringId, OldDebts.ThanksEvent, 0, 0)];
        root.References["lines"] = [new(line.StringId, 0, 0, 0)];
        root.Bools["monologue"] = true;
        root.Floats["chance temporary"] = root.Floats["chance permanent"] = 100;
        line.Floats["chance temporary"] = line.Floats["chance permanent"] = 100;
        line.Strings["text0"] = "This is where I left my arm.";
        var talk = new DialogueSystem(W.Data([voice, pack, root, line]), new DialogueSettings { AmbientEvents = true });
        using var world = W.World(new LwSystem(null, talk, HuntersWorldTests.Data()), talk);
        var deeds = new LwDeeds([], HuntersWorldTests.Data());
        var away = new LwDeeds([], null) { Record = deeds.Record };      // the same squad with no town under it: "out on the road"
        var town = new Vector3(5000, 150, 2000);
        W.Spawn(world, "Leaf", W.Player, town);
        var ruka = W.Spawn(world, "Ruka", W.Player, town + Vector3.UnitX * 20);      // not the leader: the game never asks them
        world.RunTicks(2);
        string who = deeds.Who(world.Characters.Cold(ruka.Slot)!);
        deeds.Record.LimbLost(who, "arm", "Squin");
        bool Speaks()
        {
            bool said = false;
            for (int t = 0; t < 180; t++) { world.RunTicks(1); said |= talk.PublishSpeech().Any(b => b.Speaker == ruka); }
            return said;
        }
        LwDeeds.Register(world, deeds);
        Assert.False(Speaks());                        // the first look: a save made in town, or the wound itself
        LwDeeds.Register(world, away);
        Assert.False(Speaks());
        LwDeeds.Register(world, deeds);
        Assert.True(Speaks());
    }

    [Fact]
    public void Nobody_gossips_about_hiring_someone_who_joined_or_died()
    {
        using var world = W.World();
        var reva = W.Spawn(world, "Reva", W.Bandits, Vector3.Zero);
        world.RunTicks(1);
        Assert.True(LwMod.StillAbout(world, "nobody-met-yet"));
        world.Uniques.Bind("r-Reva", reva);
        Assert.True(LwMod.StillAbout(world, "r-Reva"));
        var mine = W.Spawn(world, "Reva", W.Player, Vector3.UnitX * 50);
        world.Uniques.Bind("r-Reva2", mine);
        Assert.False(LwMod.StillAbout(world, "r-Reva2"));
        world.Uniques.Died("r-Reva", false);
        Assert.False(LwMod.StillAbout(world, "r-Reva"));
    }

    [Theory]
    [InlineData(TownType.Town, "United Cities", true)]
    [InlineData(TownType.Village, "United Cities", true)]
    [InlineData(TownType.Outpost, "Tech Hunters", true)]
    [InlineData(TownType.Outpost, "Skin Bandits", false)]
    [InlineData(TownType.Nest, "United Cities", false)]
    [InlineData(TownType.Ruins, "United Cities", false)]
    public void Only_a_place_people_live_in_is_a_town_to_the_squad(TownType type, string owner, bool town)
    {
        var data = HuntersWorldTests.Data(type, townFaction: owner);
        using var world = W.World();
        LwState.Register(world, new LwState { Data = data });
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(5000, 150, 2000));
        var road = W.Spawn(world, "Ruka", W.Player, new Vector3(-9000, 150, 2000));
        world.RunTicks(1);
        Assert.Equal(town, LwMod.LivedIn(world, leaf));
        Assert.False(LwMod.LivedIn(world, road));
    }
}

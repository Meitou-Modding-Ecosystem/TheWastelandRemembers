using System.Numerics;
using System.Reflection;
using HarmonyLib;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Items;
using Xunit;

[Collection("settings")]
public sealed class SquadMembershipWorldTests
{
    internal static CharacterId Resident(World world, string fiefdomTag = "town")
    {
        var residents = new Squad { Id = world.Squads.NextId(), TemplateId = "residents", Faction = W.Player };
        world.Squads.Add(residents);
        var tags = typeof(Squad).GetProperty("ModTags")!;
        Assert.IsAssignableFrom<IDictionary<string, string>>(tags.GetValue(residents))["fiefdom"] = fiefdomTag;
        return W.Spawn(world, "Resident", W.Player, Vector3.Zero, squad: residents.Id);
    }

    [Theory]
    [InlineData("town")]
    [InlineData("caravan:town:rivergate:1")]
    [InlineData("patrol:town:rivergate:1")]
    public void A_courier_copy_carried_by_fiefdom_does_not_count_for_the_squad(string fiefdomTag)
    {
        if (typeof(Squad).GetProperty("ModTags") is null) return;
        using var world = W.World();
        var resident = Resident(world, fiefdomTag);
        var bag = new Inventory();
        world.Characters.Cold(resident.Slot)!.Inventory = bag;
        var copy = new ItemInstance { Record = "page", Name = "Folded page" };
        bag.Items.Add(copy);

        Assert.Equal(0, LwMod.SquadCarries(world, "page"));

        var squadBag = new Inventory();
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero, squadBag);
        bag.Items.Clear();
        squadBag.Items.Add(copy);
        Assert.Equal(1, LwMod.SquadCarries(world, "page"));
    }

    [Fact]
    public void Skill_notices_only_cover_squad_members()
    {
        if (typeof(Squad).GetProperty("ModTags") is null || Notices.LevelUpNotifyLoaded) return;
        using var world = W.World();
        var resident = Resident(world);
        var leaf = W.Spawn(world, "Notice fixture Leaf", W.Player, Vector3.Zero);
        var residentStats = world.Characters.Cold(resident.Slot)!.Stats = new CharacterStats { [StatsEnumerated.Katanas] = 10 };
        var leafStats = world.Characters.Cold(leaf.Slot)!.Stats = new CharacterStats { [StatsEnumerated.Katanas] = 10 };
        var mode = Notices.Mode;
        try
        {
            Notices.Mode = "Skills only";
            world.RunTicks(1);
            Notices.Watch(world, null);
            residentStats[StatsEnumerated.Katanas] = leafStats[StatsEnumerated.Katanas] = 11;
            Notices.Watch(world, null);
            world.RunTicks(151);
            Notices.Watch(world, null);

            var skills = Notices.Current().Where(line => line.N.Kind == Notices.Kind.Skill);
            Assert.DoesNotContain(skills, line => line.N.Text == Notices.SkillLine("Resident", "Katanas", 11));
            Assert.Contains(skills, line => line.N.Text == Notices.SkillLine("Notice fixture Leaf", "Katanas", 11));
        }
        finally { Notices.Mode = mode; }
    }

    static object? fixtureSight;

    static bool InFixtureBar(object __instance, ref string? __result)
    {
        if (!ReferenceEquals(__instance, fixtureSight)) return true;
        __result = "fixture-bar";
        return false;
    }

    [Fact]
    public void An_independent_resident_does_not_prompt_bar_talk_for_the_squad()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) return;
        var voice = W.Rec("r-Patron", FcsRecordType.Character, "Patron");
        var pack = W.Rec("bar-pack", (FcsRecordType)73, "Bar talk");
        var root = W.Rec("bar-root", (FcsRecordType)18, "Bar chat");
        var line = W.Rec("bar-line", (FcsRecordType)19, "Bar line");
        voice.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [new(root.StringId, 12, 0, 0)];
        root.References["lines"] = [new(line.StringId, 0, 0, 0)];
        root.Bools["monologue"] = true;
        root.Floats["chance temporary"] = root.Floats["chance permanent"] = 100;
        line.Floats["chance temporary"] = line.Floats["chance permanent"] = 100;
        line.Strings["text0"] = "The roads are rough.";
        var data = W.Data([voice, pack, root, line]);
        var dialogue = new DialogueSystem(data, new DialogueSettings { AmbientEvents = true });
        using var world = W.World(dialogue);
        var state = new LwSystem(null, dialogue, data);
        var bar = typeof(LwSystem).GetMethod("BarTalk", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Resident(world);
        var patron = W.Spawn(world, "Patron", W.Bandits, Vector3.UnitX * 100);
        world.RunTicks(2);

        var buildingOf = world.Sight.GetType().GetMethod("BuildingOf", [typeof(int)])!;
        var harmony = new Harmony("twr.test.bar-audience");
        try
        {
            fixtureSight = world.Sight;
            harmony.Patch(buildingOf, prefix: new HarmonyMethod(typeof(SquadMembershipWorldTests), nameof(InFixtureBar)));
            bar.Invoke(state, [world]);
            world.RunTicks(12);
            Assert.DoesNotContain(dialogue.PublishSpeech(), bubble => bubble.Speaker == patron);

            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            world.RunTicks(2);
            bar.Invoke(state, [world]);
            world.RunTicks(12);
            Assert.Contains(dialogue.PublishSpeech(), bubble => bubble.Speaker == patron && bubble.Text == line.Strings["text0"]);
        }
        finally
        {
            fixtureSight = null;
            harmony.Unpatch(buildingOf, HarmonyPatchType.Prefix, harmony.Id);
        }
    }

    [Fact]
    public void A_rumour_needs_a_squadmate_in_earshot()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) return;
        using var world = W.World();
        Resident(world);
        Assert.False(GossipLink.InEarshot(world, Vector3.Zero));

        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        Assert.True(GossipLink.InEarshot(world, Vector3.Zero));
    }

    [Fact]
    public void A_residents_blow_does_not_start_outlaw_retaliation_against_the_squad()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) return;
        using var world = W.World();
        var outlaw = new CampCode(0, "Fixture outlaw", "fixture-outlaw", "fixture-crew", []);
        var camps = new OutlawCampsSystem([outlaw], null, null);
        var resident = Resident(world);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var squad = world.Squads.NextId();
        var victim = W.Spawn(world, "Outlaw guard", W.Bandits, Vector3.Zero, squad: squad);
        world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1,
            TemplateId = outlaw.Squad, Faction = W.Bandits, SquadId = squad });
        var book = (CampBook)typeof(OutlawCampsSystem).GetField("book", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(camps)!;
        var apply = typeof(OutlawCampsSystem).GetMethod("ApplyBlows", BindingFlags.Instance | BindingFlags.NonPublic)!;

        camps.HitResolved(world, W.Hit(world, resident, victim));
        apply.Invoke(camps, [world]);
        Assert.Null(book.StruckOf(0));

        camps.HitResolved(world, W.Hit(world, leaf, victim));
        apply.Invoke(camps, [world]);
        Assert.NotNull(book.StruckOf(0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_squad_carrying_an_unannounced_rival_ends_their_grudge(bool residentCarries)
    {
        if (typeof(Squad).GetProperty("ModTags") is null) return;
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        var resident = Resident(world);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var enemy = W.Spawn(world, "Opponent", W.Bandits, new Vector3(500, 150, 0));
        var opponent = world.Characters.Cold(enemy.Slot)!;

        rivals.Hit(world, W.Hit(world, leaf, enemy), opponent, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
        rivals.FightEnded(world, won: true);
        typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!.SetValue(opponent, residentCarries ? resident : leaf);
        world.GameHours += 10;
        world.RunTicks(121);

        Assert.Equal(residentCarries, rivals.Told().Any());
    }
}

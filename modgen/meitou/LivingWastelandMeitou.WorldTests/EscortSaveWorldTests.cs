using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Content;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

[Collection("settings")]
public sealed class EscortSaveWorldTests
{
    static Squad AddSquad(SimWorld world, string name, Vector3 at = default)
    {
        var squad = new Squad { Id = world.Squads.NextId(), Name = name, TemplateId = "test", Faction = W.Player };
        world.Squads.Add(squad);
        squad.Leader = W.Spawn(world, name + " leader", W.Player, at, squad: squad.Id);
        squad.Members.Add(squad.Leader);
        return squad;
    }

    internal static ModContext ContextFor(SimWorld world)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var ctor = Assert.Single(typeof(ModContext).GetConstructors(instance));
        var args = ctor.GetParameters();
        var info = new ModInfo("EscortFixture", "EscortFixture.mod", default);
        var manifest = new CodeModManifest("EscortFixture", 2, [], typeof(LwMod).FullName!);
        var mod = Assert.Single(args[0].ParameterType.GetConstructors(instance)).Invoke([info, manifest]);
        var data = W.Data([]);
        return W.NewContext(ctor, mod, Activator.CreateInstance(args[1].ParameterType, nonPublic: true),
            data.Db, data, (Func<SimWorld?>)(() => world), null);
    }

    static Blackboard Contract(Squad escort, CharacterId guarding, double hours)
    {
        var bodyguard = new AiPackage { Id = SquadRoles.EscortPackage, Name = "Bodyguard", Roles = [[], [], [], [], []] };
        var board = new Blackboard([new SlottedPackage(0, bodyguard)]);
        escort.Ai = board;
        typeof(Squad).GetProperty("Autonomous")!.SetValue(escort, true);
        var start = typeof(Blackboard).GetMethods().First(m => m.Name == "StartContract" && m.GetParameters().Length >= 5);
        var args = new List<object?> { bodyguard, 0d, hours, null, guarding };
        args.AddRange(start.GetParameters().Skip(5).Select(p => p.HasDefaultValue ? p.DefaultValue : false));
        start.Invoke(board, args.ToArray());
        return board;
    }

    [SkippableFact]
    public void An_escort_does_not_reset_its_contract_before_expiry()
    {
        if (!SquadRoles.Available) throw new SkipException("can't run here: !SquadRoles.Available");
        using var world = W.World();
        world.GameHours = 0;
        var escort = AddSquad(world, "Escort");
        var runner = AddSquad(world, "Runner");
        Contract(escort, runner.Leader, 10);
        var core = new LwCore();
        SquadRoles.SetEscortPreference(world, core, escort.Id, runner.Id);
        var prior = SquadRoles.Context;
        try
        {
            SquadRoles.Context = ContextFor(world);
            SquadRoles.Refresh(world, core);
            if (typeof(Squad).Assembly.GetName().Version < new Version(0, 24, 3))
            {
                Assert.Contains(world.Commands.TakeDue(world.Tick), command => command.GetType().Name == "StartContract");
                return;
            }
            Assert.Empty(world.Commands.TakeDue(world.Tick));

            world.GameHours = 11;
            SquadRoles.Refresh(world, core);
            Assert.Contains(world.Commands.TakeDue(world.Tick), command => command.GetType().Name == "StartContract");
        }
        finally { SquadRoles.Context = prior; }
    }

    [SkippableFact]
    public void An_escort_reports_its_distance_and_a_missing_target()
    {
        if (!SquadRoles.Available) throw new SkipException("can't run here: !SquadRoles.Available");
        using var world = W.World();
        world.GameHours = 0;
        var escort = AddSquad(world, "Escort");
        var runner = AddSquad(world, "Runner");
        Contract(escort, runner.Leader, 100);
        var core = new LwCore();
        SquadRoles.SetEscortPreference(world, core, escort.Id, runner.Id);

        string Status()
        {
            SquadRoles.Refresh(world, core);
            Assert.Null(SquadRoles.Problem);
            return SquadRoles.RoleLabel(Assert.Single(SquadRoles.Squads, r => r.Id == escort.Id));
        }

        Assert.EndsWith("(guarding)", Status());
        world.Characters.Next[runner.Leader.Slot].Position = Vector3.UnitX * 600;
        Assert.EndsWith("(catching up)", Status());
        world.Characters.Next[runner.Leader.Slot].Dormant = true;
        Assert.EndsWith("(target out of reach)", Status());
    }

    [SkippableFact]
    public void Bodyguard_guards_the_contract_target_even_when_the_target_is_carried()
    {
        if (!SquadRoles.Available || typeof(Squad).Assembly.GetName().Version < new Version(0, 24, 3)) throw new SkipException("can't run here: !SquadRoles.Available || typeof(Squad).Assembly.GetName().Version < new Version(0, 24, 3)");
        using var world = W.World();
        world.GameHours = 0;
        var escort = AddSquad(world, "Escort");
        var runner = AddSquad(world, "Runner");
        var standIn = W.Spawn(world, "Stand-in", W.Player, Vector3.Zero, squad: runner.Id);
        runner.Members.Add(standIn);
        var leader = world.Characters.Cold(runner.Leader.Slot)!;
        typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!.SetValue(leader, standIn);
        var board = Contract(escort, runner.Leader, 100);

        var guarded = typeof(AiSystem).GetMethod("Guarded", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(guarded);
        var targeting = Enum.Parse(guarded.GetParameters()[0].ParameterType, "SquadMission");
        Assert.Equal(runner.Leader, Assert.IsType<CharacterId>(guarded.Invoke(null, [targeting, escort, board])));

        var core = new LwCore();
        SquadRoles.SetEscortPreference(world, core, escort.Id, runner.Id);
        SquadRoles.Refresh(world, core);
        Assert.EndsWith("(guarding)", SquadRoles.RoleLabel(Assert.Single(SquadRoles.Squads, r => r.Id == escort.Id)));
    }

    [SkippableFact]
    public void An_escort_follows_the_same_squad_after_runtime_numbers_change()
    {
        var property = typeof(Squad).GetProperty("ModTags");
        if (!SquadRoles.Available || property is null) throw new SkipException("can't run here: !SquadRoles.Available || property is null");
        var system = new LwSystem(null, null, null);
        var world = W.World(system);
        var escort = AddSquad(world, "Escort");
        var runner = AddSquad(world, "Runner");
        system.Inputs(world, [new SetEscort(escort.Id, runner.Id) { Tick = world.Tick }]);

        using var save = new MemoryStream();
        system.Write(save);
        save.Position = 0;
        var reloaded = new LwSystem(null, null, null);
        reloaded.Read(save);
        var next = W.World(reloaded);
        next.GameHours = world.GameHours;
        var unrelated = AddSquad(next, "Unrelated");
        var newRunner = AddSquad(next, "Runner renamed");
        var newEscort = AddSquad(next, "Escort");
        Assert.Equal(escort.Id, unrelated.Id);
        Assert.NotEqual(escort.Id, newEscort.Id);

        var tags = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Saving.ModTagSave")!;
        void ReloadTags(Squad before, Squad after)
        {
            var record = W.Rec("squad-save", FcsRecordType.SquadTemplate, "Squad save");
            tags.GetMethod("Write", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [record, property.GetValue(before)]);
            tags.GetMethod("Read", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [record, property.GetValue(after)]);
        }
        ReloadTags(escort, newEscort);
        ReloadTags(runner, newRunner);
        var escortTags = Assert.IsAssignableFrom<IDictionary<string, string>>(property.GetValue(newEscort));
        var runnerTags = Assert.IsAssignableFrom<IDictionary<string, string>>(property.GetValue(newRunner));
        Assert.True(escortTags.TryGetValue("LivingWastelandMeitou", out var escortTag), "The escort has no saved identity");
        Assert.True(runnerTags.TryGetValue("LivingWastelandMeitou", out var runnerTag), "The target has no saved identity");
        Assert.NotEqual(escortTag, runnerTag);

        next.RunTicks(30);
        Assert.True(SquadRoles.Problem is null, SquadRoles.Problem);
        Assert.Equal(newRunner.Id, Assert.Single(SquadRoles.Squads, r => r.Id == newEscort.Id).EscortOf);
        Assert.Equal(-1, Assert.Single(SquadRoles.Squads, r => r.Id == unrelated.Id).EscortOf);
    }

    [Fact]
    public void A_legacy_escort_number_is_not_reused_and_quest_state_still_loads()
    {
        using var save = new MemoryStream();
        using (var writer = new BinaryWriter(save, System.Text.Encoding.UTF8, true))
        {
            writer.Write(2);
            writer.Write("@escort 0"); writer.Write(2);
            writer.Write("Quest A job"); writer.Write(1);
        }
        save.Position = 0;
        var loaded = new LwSystem(null, null, null);
        loaded.Read(save);
        var world = W.World(loaded);
        world.RunTicks(2);
        var core = LwState.For(world).Core;
        Assert.Equal(0, core.Get("@escort 0"));
        Assert.Equal(1, core.Get("Quest A job"));
    }
}

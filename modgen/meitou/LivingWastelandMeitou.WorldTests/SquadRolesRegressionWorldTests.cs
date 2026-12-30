using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

public sealed class AlphaFakeCurrent { public string Id => "current-alpha"; }
public sealed class BetaFakeCurrent { public string Id => "current-beta"; }
public sealed class AlphaFakeContract { public string Id => "contract-alpha"; }
public sealed class BetaFakeContract { public string Id => "contract-beta"; }
public sealed class AlphaFakeBoard
{
    public AlphaFakeCurrent Current { get; } = new();
    public AlphaFakeContract Contract { get; } = new();
    public CharacterId MissionTarget => CharacterId.None;
    public double ContractEnd => 111.5;
}
public sealed class BetaFakeBoard
{
    public BetaFakeCurrent Current { get; } = new();
    public BetaFakeContract Contract { get; } = new();
    public CharacterId MissionTarget => CharacterId.None;
    public double ContractEnd => 222.5;
}

/// <summary>Regressions from the hot-path review of SquadRoles: tagged vs legacy escort lookup, allocation-free keys, atomic bindings.</summary>
[Collection("settings")]
public sealed class SquadRolesRegressionWorldTests
{
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string ModId = "LivingWastelandMeitou";

    static Squad AddSquad(SimWorld world, string name, Vector3 at = default)
    {
        var squad = new Squad { Id = world.Squads.NextId(), Name = name, TemplateId = "test", Faction = W.Player };
        world.Squads.Add(squad);
        var leader = W.Spawn(world, name + " leader", W.Player, at, squad: squad.Id);
        squad.Leader = leader;
        squad.Members.Add(leader);
        return squad;
    }

    [SkippableFact]
    public void Tagged_engine_with_zero_tagged_squads_ignores_legacy_escort_keys_in_Refresh()
    {
        var modTags = typeof(Squad).GetProperty("ModTags");
        Skip.If(modTags is null || !SquadRoles.Available, "this Meitou has no squad ModTags or squad autonomy");
        var priorSquads = SquadRoles.Squads;
        var priorContext = SquadRoles.Context;
        try
        {
            SquadRoles.Context = null;
            using var world = W.World();
            var escort = AddSquad(world, "Escort");
            var target = AddSquad(world, "Runner");
            foreach (var sq in new[] { escort, target })
                Assert.False(Assert.IsAssignableFrom<IDictionary<string, string>>(modTags.GetValue(sq)).ContainsKey(ModId));

            var core = new LwCore();
            core.Set(SquadRoles.EscortKey(escort.Id), target.Id + 1);

            SquadRoles.Refresh(world, core);

            Assert.Null(SquadRoles.Problem);
            var row = Assert.Single(SquadRoles.Squads, r => r.Id == escort.Id);
            Assert.Equal(-1, row.EscortOf);
            Assert.Null(row.EscortStatus);
            Assert.Equal(-1, Assert.Single(SquadRoles.Squads, r => r.Id == target.Id).EscortOf);
        }
        finally
        {
            SquadRoles.Squads = priorSquads;
            SquadRoles.Context = priorContext;
        }
    }

    [SkippableFact]
    public void Tagged_engine_with_some_tagged_squads_reads_tag_links_and_never_legacy_keys()
    {
        var modTags = typeof(Squad).GetProperty("ModTags");
        Skip.If(modTags is null || !SquadRoles.Available, "this Meitou has no squad ModTags or squad autonomy");
        var priorSquads = SquadRoles.Squads;
        var priorContext = SquadRoles.Context;
        try
        {
            SquadRoles.Context = null;
            using var world = W.World();
            var escort = AddSquad(world, "Escort");
            var target = AddSquad(world, "Runner");
            var other = AddSquad(world, "Other");
            var untagged = AddSquad(world, "Untagged");
            Assert.IsAssignableFrom<IDictionary<string, string>>(modTags.GetValue(escort))[ModId] = "11";
            Assert.IsAssignableFrom<IDictionary<string, string>>(modTags.GetValue(target))[ModId] = "22";
            Assert.IsAssignableFrom<IDictionary<string, string>>(modTags.GetValue(other))[ModId] = "33";

            var core = new LwCore();
            core.Set("@escort-tag 11", 22);
            // Legacy keys, if ever consulted, would point these squads at the wrong targets.
            core.Set(SquadRoles.EscortKey(escort.Id), other.Id + 1);
            core.Set(SquadRoles.EscortKey(target.Id), other.Id + 1);
            core.Set(SquadRoles.EscortKey(untagged.Id), other.Id + 1);

            SquadRoles.Refresh(world, core);

            Assert.Null(SquadRoles.Problem);
            Assert.Equal(target.Id, Assert.Single(SquadRoles.Squads, r => r.Id == escort.Id).EscortOf);
            Assert.Equal(-1, Assert.Single(SquadRoles.Squads, r => r.Id == target.Id).EscortOf);
            Assert.Equal(-1, Assert.Single(SquadRoles.Squads, r => r.Id == untagged.Id).EscortOf);
        }
        finally
        {
            SquadRoles.Squads = priorSquads;
            SquadRoles.Context = priorContext;
        }
    }

    [Fact]
    public void EscortTargetOf_branches_on_tagged_capability_and_allocates_no_strings()
    {
        var method = typeof(SquadRoles).GetMethod("EscortTargetOf", StaticAny);
        Assert.NotNull(method);
        var fn = method.CreateDelegate<Func<LwCore, Squad, Dictionary<int, int>?, int>>();

        var squad = new Squad { Id = 12345, TemplateId = "test" };
        var core = new LwCore();
        const int legacyTarget = 6789;
        core.Set(SquadRoles.EscortKey(squad.Id), legacyTarget + 1);

        // Legacy engine (tagged == null): reads legacy @escort <id> keys.
        Assert.Equal(legacyTarget, fn(core, squad, null));

        // Tagged engine with 0 tagged squads: must ignore legacy @escort keys even though core holds a live one.
        var noTags = new Dictionary<int, int>();
        Assert.Equal(-1, fn(core, squad, noTags));

        var modTags = typeof(Squad).GetProperty("ModTags");
        if (modTags?.GetValue(squad) is IDictionary<string, string> tags)
        {
            tags[ModId] = "11";
            core.Set("@escort-tag 11", 22);
            var map = new Dictionary<int, int> { [22] = 4242 };
            Assert.Equal(4242, fn(core, squad, map));           // tag 11 -> target tag 22 -> runtime squad id 4242
            Assert.Equal(-1, fn(core, squad, noTags));          // no tagged squads -> still ignores legacy @escort key
            map[22] = -1;                                      // duplicate tag on target: ambiguous, no escort
            Assert.Equal(-1, fn(core, squad, map));
            map[22] = 4242;
            core.Set("@escort-tag 11", 77);                     // target tag not present among player squads
            Assert.Equal(-1, fn(core, squad, map));
            core.Set("@escort-tag 11", 22);

            // Tagged steady state, including the mapped lookup, allocates nothing per squad.
            for (int i = 0; i < 500; i++) _ = fn(core, squad, map);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10_000; i++) _ = fn(core, squad, map);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // Legacy steady state allocates nothing per squad either.
        for (int i = 0; i < 500; i++) _ = fn(core, squad, null);
        long legacyBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++) _ = fn(core, squad, null);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - legacyBefore);
    }

    [Fact]
    public async Task Board_and_id_bindings_are_published_atomically_under_concurrent_cold_start_and_type_switches()
    {
        var boardMethod = typeof(SquadRoles).GetMethod("BoardFor", StaticAny);
        var contractIdMethod = typeof(SquadRoles).GetMethod("ContractIdFor", StaticAny);
        var currentIdMethod = typeof(SquadRoles).GetMethod("CurrentIdFor", StaticAny);
        Assert.NotNull(boardMethod);
        Assert.NotNull(contractIdMethod);
        Assert.NotNull(currentIdMethod);

        var holderType = boardMethod.ReturnType;
        var idHolderType = contractIdMethod.ReturnType;
        var typeField = holderType.GetField("Type", StaticAny | BindingFlags.Instance);
        var getCurrentField = holderType.GetField("GetCurrent", StaticAny | BindingFlags.Instance);
        var getContractField = holderType.GetField("GetContract", StaticAny | BindingFlags.Instance);
        var getEndField = holderType.GetField("GetContractEnd", StaticAny | BindingFlags.Instance);
        var idTypeField = idHolderType.GetField("Type", StaticAny | BindingFlags.Instance);
        var getIdField = idHolderType.GetField("GetId", StaticAny | BindingFlags.Instance);
        Assert.NotNull(typeField);
        Assert.NotNull(getCurrentField);
        Assert.NotNull(getContractField);
        Assert.NotNull(getEndField);
        Assert.NotNull(idTypeField);
        Assert.NotNull(getIdField);

        // Every delegate field on a published holder must be non-null for these property-bearing fake types.
        var boardCacheField = typeof(SquadRoles).GetField("boardBinding", StaticAny);
        var contractCacheField = typeof(SquadRoles).GetField("contractBinding", StaticAny);
        var currentCacheField = typeof(SquadRoles).GetField("currentBinding", StaticAny);

        const int Workers = 8;
        const int Rounds = 6;
        var errors = new ConcurrentQueue<string>();
        int failures = 0;

        for (int round = 0; round < Rounds; round++)
        {
            // Force cold-start races on every round where the holder cache slots exist.
            boardCacheField?.SetValue(null, null);
            contractCacheField?.SetValue(null, null);
            currentCacheField?.SetValue(null, null);

            using var gate = new Barrier(Workers);
            var tasks = new Task[Workers];
            for (int t = 0; t < Workers; t++)
            {
                int workerId = t;
                tasks[t] = Task.Factory.StartNew(() =>
                {
                    try
                    {
                        var boardA = new AlphaFakeBoard();
                        var boardB = new BetaFakeBoard();
                        if (!gate.SignalAndWait(TimeSpan.FromSeconds(20))) throw new TimeoutException("start barrier timed out");
                        for (int i = 0; i < 3000; i++)
                        {
                            bool isA = ((i * 31 + workerId * 17 + round) & 3) < 2;
                            Type want = isA ? typeof(AlphaFakeBoard) : typeof(BetaFakeBoard);
                            object holder = boardMethod.Invoke(null, [want])!;
                            Type bound = Assert.IsAssignableFrom<Type>(typeField.GetValue(holder));
                            if (bound != want) throw new InvalidOperationException($"holder Type {bound} != requested {want}");

                            var getContract = Assert.IsAssignableFrom<Func<object, object?>>(getContractField.GetValue(holder));
                            var getCurrent = Assert.IsAssignableFrom<Func<object, object?>>(getCurrentField.GetValue(holder));
                            var getEnd = Assert.IsAssignableFrom<Func<object, double>>(getEndField.GetValue(holder));

                            // Invoke the holder's delegates on its OWN Type's instance; mismatched delegates would throw InvalidCastException.
                            object board = bound == typeof(AlphaFakeBoard) ? boardA : boardB;
                            string wantSuffix = bound == typeof(AlphaFakeBoard) ? "alpha" : "beta";
                            double wantEnd = bound == typeof(AlphaFakeBoard) ? 111.5 : 222.5;
                            if (Math.Abs(getEnd(board) - wantEnd) > 1e-9) throw new InvalidOperationException("ContractEnd delegate mismatch");

                            object contract = getContract(board) ?? throw new InvalidOperationException("GetContract returned null");
                            object idHolder = contractIdMethod.Invoke(null, [contract.GetType()])!;
                            Type idOwner = Assert.IsAssignableFrom<Type>(idTypeField.GetValue(idHolder));
                            var getId = Assert.IsAssignableFrom<Func<object, string?>>(getIdField.GetValue(idHolder));
                            string? contractId = getId(contract);
                            if (idOwner != contract.GetType() || contractId != "contract-" + wantSuffix)
                                throw new InvalidOperationException($"contract Id binding mismatch: {contractId} ({idOwner}) != {wantSuffix}");

                            object current = getCurrent(board) ?? throw new InvalidOperationException("GetCurrent returned null");
                            object curIdHolder = currentIdMethod.Invoke(null, [current.GetType()])!;
                            var getCurId = Assert.IsAssignableFrom<Func<object, string?>>(getIdField.GetValue(curIdHolder));
                            string? curId = getCurId(current);
                            if (curId != "current-" + wantSuffix)
                                throw new InvalidOperationException($"current Id binding mismatch: {curId} != {wantSuffix}");
                        }
                    }
                    catch (Exception e)
                    {
                        if (Interlocked.Increment(ref failures) <= 8) errors.Enqueue(e.ToString());
                    }
                }, TaskCreationOptions.LongRunning);
            }

            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(90));
        }

        Assert.True(Volatile.Read(ref failures) == 0, string.Join("\n", errors));
    }

    [SkippableFact]
    public async Task Concurrent_EscortContract_reads_on_real_squads_agree_with_single_thread_reads()
    {
        if (!SquadRoles.Available) throw new SkipException("this Meitou lacks squad autonomy");
        var startAny = typeof(Blackboard).GetMethods().FirstOrDefault(m => m.Name == "StartContract" && m.GetParameters().Length >= 5);
        Skip.If(startAny is null, "this Meitou's Blackboard has no StartContract overload");

        using var world = W.World();
        world.GameHours = 10;
        var escort = AddSquad(world, "Escort");
        var runner = AddSquad(world, "Runner");
        var bodyguard = new AiPackage { Id = SquadRoles.EscortPackage, Name = "Bodyguard", Roles = [[], [], [], [], []] };
        var board = new Blackboard([new SlottedPackage(0, bodyguard)]);
        escort.Ai = board;
        var args = new List<object?> { bodyguard, 0d, 500d, null, runner.Leader };
        args.AddRange(startAny.GetParameters().Skip(5).Select(p => p.HasDefaultValue ? p.DefaultValue : false));
        startAny.Invoke(board, args.ToArray());

        var method = typeof(SquadRoles).GetMethod("EscortContract", StaticAny);
        Assert.NotNull(method);

        const int Workers = 8;
        using var gate = new Barrier(Workers);
        var tasks = new Task[Workers];
        for (int t = 0; t < Workers; t++)
        {
            tasks[t] = Task.Factory.StartNew(() =>
            {
                gate.SignalAndWait();
                for (int i = 0; i < 2000; i++)
                {
                    var (package, aim, ends) = ((string? Package, CharacterId Aim, double Ends))method.Invoke(null, [escort])!;
                    Assert.Equal(SquadRoles.EscortPackage, package);
                    Assert.Equal(runner.Leader, aim);
                    Assert.True(ends > 0);
                }
            }, TaskCreationOptions.LongRunning);
        }
        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(60));
    }
}

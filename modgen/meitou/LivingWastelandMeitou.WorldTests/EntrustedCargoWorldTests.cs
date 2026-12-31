using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Xunit;
using Action = LivingWasteland.MeitouMod.EntrustedCargo.Action;
using static LivingWasteland.MeitouMod.EntrustedCargo;

[Collection("settings")]
public sealed class EntrustedCargoWorldTests : IDisposable
{
    const string Job = "Quest cargo_test", Item = "cargo-item";
    static readonly JobDetails Terms = new("Test delivery", null, 750, ["Tech Hunters"], [["Tech Hunters"]],
        Cargo: new(30800, Item, "guild", "Traders Guild", "tech", 2000, 5));
    readonly bool oldEnabled = LwMod.Settings.EntrustedCargo, oldJobs = LwMod.Settings.Jobs;
    readonly string[] oldCargo = JobsPage.CargoJobs;
    readonly IReadOnlyDictionary<string, JobDetails> oldDetails = JobsPage.Details;

    public EntrustedCargoWorldTests()
    {
        LwMod.Settings.EntrustedCargo = LwMod.Settings.Jobs = true;
        JobsPage.CargoJobs = [Job];
        JobsPage.Details = new Dictionary<string, JobDetails> { [Job] = Terms };
    }

    public void Dispose()
    {
        (LwMod.Settings.EntrustedCargo, LwMod.Settings.Jobs) = (oldEnabled, oldJobs);
        (JobsPage.CargoJobs, JobsPage.Details) = (oldCargo, oldDetails);
    }

    static Meitou.Simulation.Population.PopulationData Data() => W.Data([
        W.Rec("guild", FcsRecordType.Faction, "Traders Guild"), W.Rec("tech", FcsRecordType.Faction, "Tech Hunters"),
        W.Rec(Item, FcsRecordType.Item, "Sealed Crate"),
    ]);

    [Fact]
    public void Delivery_requires_the_crate_and_the_recipient_and_pays_once()
    {
        var data = Data();
        using var world = W.World(new LwSystem(null, null, data));
        var bag = new Inventory();
        var player = W.Spawn(world, "Courier", W.Player, default, bag);
        var issuer = W.Spawn(world, "Guild trader", data.FactionIndex("guild"), default);
        var recipient = W.Spawn(world, "Tech hunter", data.FactionIndex("tech"), default);
        world.RunTicks(2);
        var state = LwState.For(world);
        long purse = world.Player.Money;
        Assert.False(Apply(world, state, recipient, player, Job, Terms, Action.Accept));
        Assert.True(Apply(world, state, issuer, player, Job, Terms, Action.Accept));
        Assert.False(Apply(world, state, issuer, player, Job, Terms, Action.Accept));
        Assert.False(Apply(world, state, issuer, player, Job, Terms, Action.Deliver));
        var crate = Assert.Single(bag.All());
        Assert.True(bag.RemoveOne(crate));
        Assert.False(Apply(world, state, recipient, player, Job, Terms, Action.Deliver));
        Assert.True(InventoryCompat.Add(bag, crate));
        Assert.True(Apply(world, state, recipient, player, Job, Terms, Action.Deliver));
        Assert.False(Apply(world, state, recipient, player, Job, Terms, Action.Deliver));
        Assert.Empty(bag.All());
        Assert.Equal(purse + 750, world.Player.Money);
        Assert.Equal(0, state.Get(LwMod.JobVariable));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Dismissal_frees_one_slot_and_the_debt_can_be_settled_once_after_reload(bool returnCrate)
    {
        var data = Data();
        int guild = data.FactionIndex("guild");
        if (returnCrate) data.Relations.Add(guild, W.Player, -28);
        var system = new LwSystem(null, null, data);
        using var world = W.World(system);
        var bag = new Inventory();
        var player = W.Spawn(world, "Courier", W.Player, default, bag);
        var issuer = W.Spawn(world, "Guild trader", guild, default);
        world.RunTicks(2);
        var state = LwState.For(world);
        float standing = data.Relations.Get(guild, W.Player);
        Assert.True(Apply(world, state, issuer, player, Job, Terms, Action.Accept));
        var row = Assert.Single(state.JobRows);
        var dismiss = new DismissJob(state, row.Id, row.Step, row.Revision) { Tick = world.Tick };
        Assert.True(JobsPage.Dismiss(world, state, dismiss));
        Assert.False(JobsPage.Dismiss(world, state, dismiss));
        Assert.Equal(returnCrate ? -29 : standing - 5, data.Relations.Get(guild, W.Player));
        Assert.Equal(0, state.Get(LwMod.JobVariable));
        Assert.True(Assert.Single(state.JobRows).Debt);
        if (!returnCrate) Assert.True(bag.RemoveOne(Assert.Single(bag.All())));

        using var save = new MemoryStream();
        system.Write(save);
        save.Position = 0;
        var restored = new LwSystem(null, null, data);
        using var loaded = W.World(restored);
        restored.Read(save);
        player = W.Spawn(loaded, "Courier", W.Player, default, bag);
        issuer = W.Spawn(loaded, "Other Guild trader", guild, default);
        loaded.RunTicks(2);
        state = LwState.For(loaded);
        state.PublishSummary(loaded);
        Assert.True(Assert.Single(state.JobRows).Debt);
        LwMod.Settings.EntrustedCargo = false;
        loaded.Player.Money = 1999;
        Assert.False(Apply(loaded, state, issuer, player, Job, Terms, Action.Repay));
        loaded.Player.Money = 2000;
        var action = returnCrate ? Action.Return : Action.Repay;
        Assert.True(Apply(loaded, state, issuer, player, Job, Terms, action));
        Assert.False(Apply(loaded, state, issuer, player, Job, Terms, action));
        Assert.Equal(standing, data.Relations.Get(guild, W.Player));
        Assert.Equal(returnCrate ? 2000L : 0, loaded.Player.Money);
        Assert.Empty(bag.All());
        Assert.Empty(state.JobRows);
        Assert.Equal(0, state.Get(LwMod.JobVariable));
    }
}

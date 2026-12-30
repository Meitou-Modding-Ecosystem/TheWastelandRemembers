using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// A rival in a squad of the wilds was gone for good when Meitou dropped that squad: a sector that unloads with more squads than its own
// number, a squad that walks into a full unloaded one, or any unload with "Wild squads stay" off. Meitou 0.47.0 asks code mods
// first (RemovalKind.WildSquadDropped, our MeitouClient #3506), and TWR keeps the squad while the grudge runs. The engine does the asking in
// every test here. They run only on a Meitou that asks.
[Collection("settings")]
public sealed class WildVetoWorldTests
{
    const int Recovering = 0, Hunting = 1;
    const string Rival = "Merrow the Unbowed";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Vector3 Origin = new(0, 150, 0), FarAway = new(100000, 150, 100000);

    sealed class Scene : IDisposable
    {
        readonly bool on = LwMod.Settings.Rivals;
        readonly Action<string> log = LwMod.Log;
        internal readonly List<string> Logged = [];
        internal readonly SimWorld World;
        internal readonly PopulationSystem Population;
        internal readonly RivalsSystem Rivals;
        internal readonly Squad Squad;
        internal readonly ulong Actor;
        internal readonly Vector3 At;
        internal readonly double Due;

        internal Scene(int phase = Recovering, double due = 24, bool grudge = true, int member = 0)
        {
            if (!PlatoonRetention.AsksForWildSquads) throw new SkipException("Meitou does not ask before it drops a squad of the wilds");
            LwMod.Log = l => { lock (Logged) Logged.Add(l); };
            LwMod.Settings.Rivals = true;
            WildTake.Bind(null);   // the sector's own way: on a Meitou with DraftSquad the squad would be a party first
            (World, Population, Rivals) = WildTakeWorldTests.WildWorld(WildTakeWorldTests.WildData(),
                (ITickSystem)Activator.CreateInstance(PlatoonRetention.BuildWatch()!)!);
            W.Spawn(World, "Leaf", W.Player, FarAway);                                     // rivals wait for a squad in the world
            World.RunTicks(300);
            Squad = WildTakeWorldTests.LoadedWildSquad(World, Population)!;
            Assert.NotNull(Squad);
            var who = Squad.Members[member];
            World.Characters.Cold(who.Slot)!.Name = Rival;
            Actor = LastingActors.Grant(World, who);
            At = World.Characters.Next[who.Slot].Position;
            Due = World.GameHours + due;
            if (grudge) Rivals.Read(W.SavedRival(Rival, "watched your squad break their crew", phase, At.X, At.Z, next: Due));
            World.RunTicks(301);                                                           // seen in the world: bound to this character
            Assert.False(LastingActors.Find(World, Actor).IsNone);
        }

        internal bool Kept => WildTake.Keeps(Population, c => LastingActors.Of(c) == Actor);
        internal bool InWorld => !LastingActors.Find(World, Actor).IsNone;

        internal IEnumerable<int> Sites()
        {
            foreach (var site in (System.Collections.IEnumerable)typeof(PopulationSystem).GetProperty("WildSites")!.GetValue(Population)!)
                yield return (int)site.GetType().GetProperty("Index")!.GetValue(site)!;
        }

        internal void Look(Vector3 at, int ticks = 600)
        {
            World.Commands.Enqueue(new FocusCommand(at) { Tick = World.Tick });
            World.RunTicks(ticks);
        }

        internal void WildSquadsStay(bool on) => typeof(PopulationSystem).GetProperty("KeepWild")!.SetValue(Population, on);

        public void Dispose()
        {
            (LwMod.Settings.Rivals, LwMod.Log) = (on, log);
            WildTake.Bind(null, real: true);
            World?.Dispose();
        }
    }

    [SkippableTheory]
    [InlineData(Recovering, 0)]
    [InlineData(Recovering, 1)]      // not the leader: every member is asked about
    [InlineData(Hunting, 0)]
    public void An_unload_that_keeps_nobody_keeps_the_rivals_squad_and_they_still_come(int phase, int member)
    {
        using var s = new Scene(phase, due: phase == Hunting ? 96 : 24, member: member);
        s.WildSquadsStay(false);
        var strangers = s.Sites().SelectMany(i => s.Population.WildSquadsOf(i)).Where(id => id != s.Squad.Id)
            .SelectMany(id => s.World.Squads.Find(id)!.Members).Select(m => LastingActors.Grant(s.World, m)).ToHashSet();
        Assert.NotEmpty(strangers);

        s.Look(FarAway);

        Assert.False(s.InWorld, "the sector never unloaded");
        Assert.True(s.Kept, "the rival's squad was dropped");
        Assert.False(WildTake.Keeps(s.Population, c => strangers.Contains(LastingActors.Of(c))), "a squad with no rival in it was kept");
        PlatoonRetention.Report(s.World);
        s.World.GameHours += 1;
        PlatoonRetention.Report(s.World);
        Assert.Contains(s.Logged, l => l.StartsWith("platoon retention:") && l.Contains("squad of the wilds with a rival in it"));

        s.World.GameHours += phase == Hunting ? 20 : 40;          // past the 12 hours that used to write them off, and past the recovery
        s.World.RunTicks(301);
        Assert.Contains(s.Rivals.Told(), r => r.Phase is "recovering" or "hunting");
        s.Look(Origin, 900);
        Assert.True(s.InWorld, "the sector did not bring them back");
        Assert.Equal("hunting", Assert.Single(s.Rivals.Told()).Phase);
    }

    [SkippableTheory]
    [InlineData("no grudge")]
    [InlineData("rivals off")]
    [InlineData("dead")]
    public void A_squad_no_live_grudge_needs_goes_as_it_always_did(string why)
    {
        using var s = new Scene(grudge: why != "no grudge");
        s.WildSquadsStay(false);
        if (why == "rivals off") LwMod.Settings.Rivals = false;
        if (why == "dead")
        {
            int slot = LastingActors.Find(s.World, s.Actor).Slot;
            typeof(Meitou.Simulation.Bodies.MedicalState).GetProperty("Dead")!.SetValue(s.World.Characters.Cold(slot)!.Medical, true);
        }
        int squad = s.Squad.Id;

        s.Look(FarAway);

        Assert.Null(s.World.Squads.Find(squad));
        Assert.False(s.Kept);
    }

    // The default ("Wild squads stay" on): since 0.46 an unloading sector drops the squads past its own number, first come first kept.
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_crowded_sector_keeps_the_rivals_squad_past_its_number(bool grudge)
    {
        using var s = new Scene(grudge: grudge);
        // no room at all, so the rival's squad is past the number whatever order the sector takes them in
        var settings = typeof(PopulationSystem).GetField("_settings", Any)!.GetValue(s.Population)!;
        settings.GetType().GetProperty("PopulationMultiplier")!.SetValue(settings, 0f);

        s.Look(FarAway);

        Assert.False(s.InWorld);
        Assert.Equal(grudge, s.Kept);
    }

    // A slave squad already out of the world whose master is dropped is asked about once, as a whole.
    [SkippableFact]
    public void A_stored_squad_with_the_rival_in_it_is_kept_and_a_strangers_is_not()
    {
        using var s = new Scene();
        s.Look(FarAway);
        Assert.True(s.Kept);
        var all = ((System.Collections.IDictionary)typeof(PopulationSystem).GetField("_keptWild", Any)!.GetValue(s.Population)!).Values
            .Cast<System.Collections.IEnumerable>().SelectMany(k => k.Cast<object>()).Select(k => (StoredSquad)k.GetType().GetProperty("Stored")!.GetValue(k)!).ToList();
        var theirs = all.Single(k => k.Members.Any(m => LastingActors.Of(m.Cold) == s.Actor));
        var other = all.First(k => k != theirs);

        Assert.True(Asked(s.World, theirs));
        Assert.False(Asked(s.World, other));
        s.World.GameHours = s.Due + RivalsSystem.WildWait - 1;
        Assert.True(Asked(s.World, theirs));
        s.World.GameHours += 2;                                   // nobody went back for them in all that time: let go
        Assert.False(Asked(s.World, theirs));
        s.World.GameHours = s.Due;
        Assert.True(Asked(s.World, theirs));
        LwMod.Settings.Rivals = false;
        Assert.False(Asked(s.World, theirs));

        static bool Asked(SimWorld world, StoredSquad squad)
        {
            object dispatcher = typeof(SimWorld).GetProperty("RemovalVetoes", Any)!.GetValue(world)!;
            var kind = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Bodies.RemovalKind")!;
            return (bool)dispatcher.GetType().GetMethod("KeepsStored", Any)!.Invoke(dispatcher, [world, squad, Enum.Parse(kind, "WildSquadDropped")])!;
        }
    }

    // A save writes a kept squad as a party. After the load that is a party TWR can tag, keep and send, however far off the squad is.
    [SkippableFact]
    public void After_a_save_and_a_load_the_kept_rival_is_a_party_that_hunts_from_off_screen()
    {
        using var s = new Scene();
        s.WildSquadsStay(false);
        s.Look(FarAway);
        Assert.True(s.Kept);
        var save = SaveCapture.Capture(s.World, s.Population.Data, new SaveClock(1, 13, 0));
        using var state = new MemoryStream();
        s.Rivals.Write(state);
        state.Position = 0;

        var (next, population, rivals) = WildTakeWorldTests.WildWorld(WildTakeWorldTests.WildData(),
            (ITickSystem)Activator.CreateInstance(PlatoonRetention.BuildWatch()!)!);
        using var _ = next;
        typeof(PopulationSystem).GetProperty("KeepWild")!.SetValue(population, false);
        SaveLoader.Load(next, save, population.Data);
        next.Commands.Enqueue(new FocusCommand(FarAway) { Tick = next.Tick });
        W.Spawn(next, "Leaf", W.Player, new Vector3(20000, 150, 0));
        next.GameHours = s.World.GameHours;
        rivals.Read(state);
        next.RunTicks(301);
        next.GameHours = s.Due + 1;
        next.RunTicks(602);

        Assert.Equal("hunting", Assert.Single(rivals.Told()).Phase);
        var party = Assert.Single(next.Platoons.All, p => p is { Dead: false } && Pursuit.ReadTag(p)?.StartsWith("lw:rival:") == true);
        Assert.NotEqual(PlatoonState.Loaded, party.State);
        var before = party.Position;
        next.RunTicks(900);
        Assert.True(Vector2.Distance(party.Position, new Vector2(20000, 0)) < Vector2.Distance(before, new Vector2(20000, 0)), "the party stood still");
    }
}

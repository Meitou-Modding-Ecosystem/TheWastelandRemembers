using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Jame (Discord, 2026-12-23): "so many rivals" he had "never met before and cannot discern who they are". The name over a rival's
/// head, asked the way the game asks: through Meitou's own interface host (0.34+).</summary>
[Collection("settings")]
public sealed class RivalNameTagWorldTests
{
    const int Recovering = 0, Hunting = 1;
    const string Name = "Hollin One-Arm", Grudge = "lost an arm to your squad";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static readonly Type? context = typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiNameTagContext");

    /// <summary>Meitou's interface host with our source registered, and another mod's before it when given.</summary>
    sealed class Tags : IDisposable
    {
        readonly object host = Activator.CreateInstance(typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!, nonPublic: true)!;
        readonly UiRegistration registration;

        internal Tags()
        {
            if (context is null) throw new SkipException("can't run here: this Meitou has no overhead name tag hook");
            Assert.True(RivalNameTags.Available);
            var ctor = typeof(UiRegistration).GetConstructors(Any).Single();
            registration = (UiRegistration)ctor.Invoke([host, "tags.test", .. ctor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
            RivalNameTags.Register(registration);
            Assert.True(Registered);
        }

        /// <summary>Meitou drops a source that throws or answers with text it refuses.</summary>
        internal bool Registered => (bool)host.GetType().GetProperty("HasNameTagOverrides")!.GetValue(host)!;

        internal (bool? Visible, string? Caption, string? Subtitle)? Over(CharacterId id, string name, bool own = false, bool showNames = true, string? subtitle = null)
        {
            var character = Activator.CreateInstance(typeof(CharacterSnapshot), nonPublic: true)!;
            typeof(CharacterSnapshot).GetProperty("Id")!.SetValue(character, id);
            typeof(CharacterSnapshot).GetProperty("Name")!.SetValue(character, name);
            var asked = Activator.CreateInstance(context!, character, own, own, showNames, own, null, null, subtitle, null)!;
            var over = host.GetType().GetMethod("NameTagOverride")!.Invoke(host, [asked]);
            Assert.True(Registered);
            object? Of(string member) => over!.GetType().GetProperty(member)!.GetValue(over);
            return over is null ? null : ((bool?)Of("Visible"), (string?)Of("Caption"), (string?)Of("Subtitle"));
        }

        public void Dispose() => registration.Dispose();
    }

    static void Run(Action<RivalsSystem, SimWorld, CharacterId> test, int phase = Hunting, bool told = true)
    {
        var (rivalsOn, tagsOn) = (LwMod.Settings.Rivals, LwMod.Settings.RivalNameTags);
        try
        {
            (LwMod.Settings.Rivals, LwMod.Settings.RivalNameTags) = (true, true);
            RivalNameTags.Clear();
            var rivals = new RivalsSystem(null);
            using var world = W.World(rivals);
            if (!told) world.GameHours = 1;                           // announced once the squad has walked away, or after 8 hours
            W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
            var hollin = W.Spawn(world, Name, W.Bandits, new Vector3(500, 150, 0));
            rivals.Read(W.SavedRival(Name, Grudge, phase, 500, 0, told: told));
            world.RunTicks(301);
            test(rivals, world, hollin);
        }
        finally
        {
            (LwMod.Settings.Rivals, LwMod.Settings.RivalNameTags) = (rivalsOn, tagsOn);
            RivalNameTags.Clear();
        }
    }

    [SkippableTheory]
    [InlineData(Recovering)]
    [InlineData(Hunting)]
    public void A_rivals_name_and_nothing_else_shows_over_their_head(int phase)
    {
        using var tags = new Tags();
        Run((_, world, hollin) =>
        {
            Assert.Equal((true, null, null), tags.Over(hollin, Name));
            var other = W.Spawn(world, "Dust Bandit", W.Bandits, new Vector3(520, 150, 0));
            world.RunTicks(120);
            Assert.Null(tags.Over(other, "Dust Bandit"));
            Assert.Null(tags.Over(hollin, "Somebody Else"));          // the id was used again after the rival left
            Assert.Null(tags.Over(hollin, Name, own: true));          // one of the player's own
            Assert.Null(tags.Over(hollin, Name, showNames: false));   // names turned off in the game's options
            Assert.Null(tags.Over(hollin, Name, subtitle: "another mod's line")?.Subtitle);          // left as it is: null changes nothing
        }, phase);
    }

    [SkippableFact]
    public void The_switch_takes_the_names_away_and_puts_them_back()
    {
        using var tags = new Tags();
        Run((_, world, hollin) =>
        {
            LwMod.Settings.RivalNameTags = false;
            Assert.Null(tags.Over(hollin, Name));                     // at once, paused or not
            world.RunTicks(60);
            Assert.Single(RivalNameTags.Shown);                      // a server with it off still tells the players who have it on
            LwMod.Settings.RivalNameTags = true;
            Assert.NotNull(tags.Over(hollin, Name));
            LwMod.Settings.Rivals = false;
            world.RunTicks(60);
            Assert.Null(tags.Over(hollin, Name));
        });
    }

    [Fact]
    public void A_rival_the_squad_has_not_heard_of_has_no_name_over_them_until_they_have() => Run((_, world, _) =>
    {
        Assert.Empty(RivalNameTags.Shown);
        world.GameHours = 9;
        world.RunTicks(361);
        Assert.Single(RivalNameTags.Shown);
    }, Recovering, told: false);

    [Fact]
    public void A_dead_rivals_name_goes_and_an_unchanged_list_stays_the_same_object() => Run((rivals, world, hollin) =>
    {
        var before = RivalNameTags.Shown;
        Assert.Equal(Name, Assert.Single(before).Value);
        world.RunTicks(120);
        Assert.Same(before, RivalNameTags.Shown);                     // a server sends it again only when it changes
        typeof(Meitou.Simulation.Bodies.MedicalState).GetProperty("Dead")!.SetValue(world.Characters.Cold(hollin.Slot)!.Medical, true);
        world.RunTicks(601);
        Assert.Equal("dead", Assert.Single(rivals.Told()).Phase);
        Assert.Empty(RivalNameTags.Shown);
    });
}

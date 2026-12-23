using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>An outlaw handed over alive, with the built mod's own hand-in line, Meitou's own payout and every system of ours running.</summary>
[Collection("settings")]
public sealed class ContractHandInWorldTests
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const string Contract = "cn_mother_brine_contract", Jobs = "LW open jobs";
    const int PayBounty = 10;

    // The line pays the bounty, closes the contract and takes one off the job count, all at once. Anything of ours that also answers the payment
    // must not take a second one off, or the other job's slot is lost (SWEEP.md F43).
    [SkippableFact]
    public void Handing_an_outlaw_to_the_giver_closes_that_contract_and_no_other_job()
    {
        using var f = Fixture.Load() ?? throw new SkipException("needs the game data and the built mod");
        f.Set("Contract " + Contract, 1);
        f.Set(Jobs, 2);
        long purse = f.World.Player.Money;
        f.World.TakeMessages();

        f.HandIn();
        f.World.RunTicks(5);

        Assert.Equal(purse + 5000, f.World.Player.Money);
        Assert.Equal(2, f.Get("Contract " + Contract));
        Assert.Equal(1, f.Get(Jobs));
        Assert.DoesNotContain(f.World.TakeMessages(), m => m.Contains("settles the contract"));
    }

    // The faction's own desk (a Police Chief) pays without any line of ours, and so does another faction's: the contract can't be handed in
    // any more, and a live outlaw can't be reported dead.
    [SkippableFact]
    public void Any_other_desk_settles_the_contract_once()
    {
        using var f = Fixture.Load() ?? throw new SkipException("needs the game data and the built mod");
        f.Set("Contract " + Contract, 1);
        f.Set(Jobs, 2);
        f.World.TakeMessages();
        Assert.Equal(5000, f.Desk.PayBounty(f.World, f.Officer, f.Player));
        f.World.RunTicks(5);
        Assert.Equal(2, f.Get("Contract " + Contract));
        Assert.Equal(1, f.Get(Jobs));
        Assert.Single(f.World.TakeMessages(), m => m.Contains("settles the contract"));
    }

    internal sealed class Fixture : IDisposable
    {
        public required World World;
        public required DialogueSystem Talk;
        public required ArrestSystem Desk;
        public required CharacterId Player, Officer;
        public required DialogueNode Line;
        public required object State;
        readonly Type conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;

        public static Fixture? Load()
        {
            var db = BuiltTalkWorldTests.LoadFixture(out string folder);
            if (db is null) return null;
            var data = PopulationData.Create(db, []);
            // On a Meitou without its own notice of a payment the mod patches the desk, once per game. An earlier test's copy of the mod has that
            // patch by now, and this copy would never hear of the payment.
            if (typeof(ArrestSystem).GetMethod("Note", Instance) is { } note)
                foreach (string owner in HarmonyLib.Harmony.GetPatchInfo(note)?.Owners.ToArray() ?? [])
                    new HarmonyLib.Harmony(owner).Unpatch(note, HarmonyLib.HarmonyPatchType.Postfix, owner);
            var pending = SystemRegistrationWorldTests.Register(typeof(LwMod).Assembly.Location, folder, data);
            T Of<T>(string name) => (T)pending.GetType().GetProperty(name, Instance)!.GetValue(pending)!;
            var population = new PopulationSystem(data);
            var desk = new ArrestSystem(new CrimeSystem(data.Relations), GameConstants.Default);
            var talk = new DialogueSystem(data, population: population) { Extensions = new SimulationExtensions(), Arrests = desk };
            foreach (var (code, handler) in Of<IReadOnlyDictionary<int, DialogueConditionHandler>>("Conditions")) talk.Extensions.DialogueConditions.Add(code, handler);
            foreach (var (code, handler) in Of<IReadOnlyDictionary<int, DialogueEffectHandler>>("Effects")) talk.Extensions.DialogueEffects.Add(code, handler);
            var build = new SystemBuildContext(data, [population, talk]);
            var made = typeof(SimulationExtensions).GetMethod("Made", BindingFlags.Static | BindingFlags.NonPublic)!;
            var systems = new List<ITickSystem> { population, talk };
            foreach (var factory in Of<IEnumerable<SystemFactory>>("Systems"))
                if (factory.Create(build) is { } system)
                {
                    made.Invoke(null, [system, factory]);
                    systems.Add(system);
                }
            var world = W.World([.. systems]);
            world.Player.Faction = data.PlayerFaction;
            int empire = data.FactionIndex("defaultEmpireFactionSID");
            var race = RaceData.From(db.OfType(FcsRecordType.Race).Single(r => r.BaseName == "Greenlander"), db);
            CharacterId Spawn(string name, int faction, Vector3 at, string? record = null) => world.Characters.Spawn(new CharacterHot { Alive = true, Position = at },
                new CharacterCold { Name = name, Race = race, IsPlayer = faction == data.PlayerFaction, Faction = faction, RecordId = record, Medical = new MedicalState([]) }, world.Tick);
            var player = Spawn("Leaf", data.PlayerFaction, Vector3.Zero);
            var officer = Spawn("Officer", empire, Vector3.UnitX * 5);
            using var codes = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "lw_codes.json")));
            string target = codes.RootElement.GetProperty("jobDetails").GetProperty("Contract " + Contract).GetProperty("targetRecord").GetString()!;
            var outlaw = Spawn("Mother Brine", data.FactionIndex("1232-gamedata.base") is >= 0 and var wild ? wild : 1, Vector3.UnitX, target);
            world.Uniques.Bind(target, outlaw);
            world.RunTicks(3);
            var captive = world.Characters.Cold(outlaw.Slot)!;
            captive.Bounties = new BountyLedger();
            captive.Bounties.Get(empire, "United Cities").Amount = 5000;
            captive.CarriedBy = player;
            world.Characters.Cold(player.Slot)!.Carrying = outlaw;
            var root = db.OfType((FcsRecordType)18).Single(r => r.Name == Contract + " - handin alive");
            var line = data.Dialogue.Node(root.StringId)!.Children.Single();
            var stateType = systems.Select(s => s.GetType().Assembly.GetType(typeof(LwState).FullName!)).First(t => t is not null)!;
            var state = stateType.GetMethod(nameof(LwState.For))!.Invoke(null, [world])!;
            return new Fixture { World = world, Talk = talk, Desk = desk, Player = player, Officer = officer, Line = line, State = state };
        }

        public int Get(string name) => (int)State.GetType().GetMethod(nameof(LwState.Get), [typeof(string)])!.Invoke(State, [name])!;
        public void Set(string name, int value) => State.GetType().GetMethod(nameof(LwState.Set))!.Invoke(State, [World, name, value]);

        /// <summary>The giver says the hand-in line: all of its effects, in Meitou's order.</summary>
        public void HandIn()
        {
            var turn = Activator.CreateInstance(conversation, nonPublic: true)!;
            conversation.GetField("Npc", Instance)!.SetValue(turn, Officer);
            conversation.GetField("Player", Instance)!.SetValue(turn, Player);
            typeof(DialogueSystem).GetMethod("RunEffects", Instance)!.Invoke(Talk, [World, turn, Line, Officer]);
        }

        public void Dispose() => World.Dispose();
    }
}

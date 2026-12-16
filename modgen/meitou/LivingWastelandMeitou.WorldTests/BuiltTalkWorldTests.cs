using System.Numerics;
using System.Reflection;
using System.Text.Json;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Population;
using Xunit;
using Xunit.Abstractions;

// The private masters are only needed for this opt-in release check.
[Collection("settings")]
public sealed class BuiltTalkWorldTests(ITestOutputHelper output)
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const string Suffix = "-LivingWasteland.mod";

    [Fact]
    public void Built_talk_to_preserves_guard_and_service_openings()
    {
        var masters = Environment.GetEnvironmentVariable("TWR_GAME_DATA");
        var mod = Environment.GetEnvironmentVariable("TWR_TALK_MOD");
        if (string.IsNullOrWhiteSpace(masters)) return;
        Assert.False(string.IsNullOrWhiteSpace(mod), "Set TWR_TALK_MOD to the built LivingWasteland.mod.");

        var order = new LoadOrder();
        foreach (string name in new[] { "gamedata.base", "Newwworld.mod", "Dialogue.mod", "rebirth.mod" })
            order.Entries.Add(new LoadOrderEntry(name, Path.Combine(masters, name)));
        order.Entries.Add(new LoadOrderEntry("LivingWasteland.mod", mod));
        var db = GameDatabase.Load(order);
        var data = PopulationData.Create(db, []);
        string folder = Path.GetDirectoryName(mod)!;
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "lw_codes.json")));
        int offer = manifest.RootElement.GetProperty("contractOffers").GetProperty("offer").GetInt32();
        var pending = SystemRegistrationWorldTests.Register(typeof(LwMod).Assembly.Location, folder, data);
        var conditions = (IReadOnlyDictionary<int, DialogueConditionHandler>)pending.GetType()
            .GetProperty("Conditions", Instance)!.GetValue(pending)!;

        var race = RaceData.From(db.OfType(FcsRecordType.Race).Single(r => r.BaseName == "Greenlander"), db);
        (string Record, string Faction, string? Template, bool Leader, bool Guard, bool Offer)[] probes =
        [
            ("52324-rebirth.mod", "defaultEmpireFactionSID", null, false, true, true),
            ("469-gamedata.base", "defaultEmpireFactionSID", null, false, true, true),
            ("18880-rebirth.mod", "1083-gamedata.base", "18881-rebirth.mod", false, true, false),
            ("11623-Dialogue (10).mod", "11624-Dialogue (10).mod", "51289-rebirth.mod", false, true, false),
            ("11623-Dialogue (10).mod", "11624-Dialogue (10).mod", "11627-Dialogue (10).mod", false, true, false),
            ("43356-Dialogue.mod", "1083-gamedata.base", "43355-Dialogue.mod", true, false, false),
            ("50388-rebirth.mod", "1233-gamedata.base", "50357-rebirth.mod", true, false, false)
        ];
        var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
        var pick = typeof(DialogueSystem).GetMethod("Pick", Instance)!;
        bool hasRetarget = pick.GetParameters().Length == 6;
        foreach (var (recordId, factionId, template, leader, guard, needsOffer) in probes)
        {
            var record = db.Find(recordId);
            Assert.NotNull(record);
            int faction = data.FactionIndex(factionId);
            Assert.True(faction >= 0, $"Missing faction {factionId} for {record.Name}.");
            if (template is not null) Assert.NotNull(db.Find(template));
            var talk = new DialogueSystem(data) { Extensions = new SimulationExtensions() };
            foreach (var (code, handler) in conditions) talk.Extensions.DialogueConditions.Add(code, handler);

            using var world = W.World(talk);
            world.Player.Faction = data.PlayerFaction;
            var player = world.Characters.Spawn(new CharacterHot { Alive = true },
                new CharacterCold { Name = "Traveller", Race = race, IsPlayer = true, Faction = data.PlayerFaction, Medical = new MedicalState([]) }, world.Tick);
            var speaker = world.Characters.Spawn(new CharacterHot { Alive = true, Position = Vector3.UnitX },
                new CharacterCold { Name = record.Name, Race = race, Faction = faction, RecordId = recordId, Medical = new MedicalState([]) }, world.Tick);
            world.RunTicks(2);

            var set = data.Dialogue.SetFor(recordId, template, leader, player: false, animal: false);
            var roots = set.For(DialogueEvents.PlayerTalkToMe);
            DialogueNode? Pick(IReadOnlyList<DialogueNode> choices)
            {
                var state = Activator.CreateInstance(conversation, nonPublic: true)!;
                conversation.GetField("Npc", Instance)!.SetValue(state, speaker);
                conversation.GetField("Player", Instance)!.SetValue(state, player);
                conversation.GetField("Event", Instance)!.SetValue(state, DialogueEvents.PlayerTalkToMe);
                conversation.GetProperty("DryRun", Instance)?.SetValue(state, true);
                object?[] pickArgs = [world, state, choices, 0, null];
                if (hasRetarget) pickArgs = [.. pickArgs, true];
                var picked = pick.Invoke(talk, pickArgs);
                return (DialogueNode?)picked?.GetType().GetProperty("Root", Instance)?.GetValue(picked);
            }

            var twr = roots.Where(root => root.StringId.EndsWith(Suffix, StringComparison.Ordinal)).ToArray();
            var winner = Pick(roots);
            var passing = twr.Where(root => Pick([root]) is not null).ToArray();
            string speakerRole = $"{record.Name} ({recordId}, squad {template ?? "none"})";
            output.WriteLine($"TWR Talk To: {speakerRole}: {passing.Length}/{twr.Length} TWR roots passed. " +
                $"Pick: {winner?.Record.Name ?? "none"} ({winner?.StringId}).");
            if (guard) Assert.True(passing.Length > 0, $"{speakerRole} has no passing TWR Talk To root.");
            else Assert.True(set.Trades || record.GetBool("is trader"), $"{record.Name} has no trading dialogue.");
            if (needsOffer)
            {
                Assert.Contains(twr, root => root.Conditions.Any(condition => condition.Condition == offer) ||
                    root.Children.Any(line => line.Conditions.Any(condition => condition.Condition == offer)));
            }
        }
    }
}

using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Xunit;

[Collection("settings")]
public sealed class HeardLatelyWorldTests
{
    const int Said = 27922;

    [SkippableFact]
    public void Only_a_spoken_marked_opening_reaches_the_record()
    {
        if (typeof(DialogueSystem).GetMethod("Line", BindingFlags.NonPublic | BindingFlags.Instance) is null) throw new SkipException("can't run here: typeof(DialogueSystem).GetMethod('Line', BindingFlags.NonPublic | BindingFlags.Instance) is null");
        var settings = LwMod.Settings;
        LwMod.Settings = new LwSettings();
        try
        {
            Assert.True(LwMod.Settings.HeardLately);
            // asked of the DLL that runs: the constant is baked into this one as it was built, and a release swaps in the release DLL
            Assert.Equal((bool)typeof(PlayTest).GetField("On")!.GetRawConstantValue()!, LwMod.Settings.MarkTwrLines);
            LwMod.Settings.MarkTwrLines = false;
            LwMod.Settings.HeardLately = true;

            var data = W.Data([.. Opening("Barman", "Mind the step.", true), .. Opening("Shopkeeper", "Welcome in.", false), .. Opening("Other", "All right?", false),
                .. Enumerable.Range(0, 20).SelectMany(n => Opening($"Traveller {n}", $"Latest opening {n}.", true))]);
            var dialogue = new DialogueSystem(data, new DialogueSettings { AmbientEvents = true }) { Extensions = new SimulationExtensions() };
            dialogue.Extensions.DialogueEffects.Add(Said, HeardLately.Record);
            using var world = W.World(dialogue);
            var listener = W.Spawn(world, "Leaf", W.Player, default);
            var barman = W.Spawn(world, "Barman", W.Bandits, default);
            var shopkeeper = W.Spawn(world, "Shopkeeper", W.Bandits, default);
            string Render() => HeardLately.Append(world, "Squad Record");
            Assert.Equal("Squad Record", Render());
            world.RunTicks(2);
            Assert.True(dialogue.FireEvent(world, shopkeeper, listener, 1));
            world.RunTicks(2);
            HeardLately.Record(new DialogueAct(world, shopkeeper, listener, new DialogueEffect(Said, 0)));
            Assert.True(dialogue.FireEvent(world, barman, listener, 1));
            world.RunTicks(2);

            Assert.Contains("-- Heard lately --", Render());
            Assert.Contains("Barman", Render());
            Assert.Contains("Mind the step.", Render());
            Assert.DoesNotContain("Welcome in.", Render());

            Assert.Contains(world.TakeSaid(), line => line.Text == "Mind the step.");
            LwMod.Settings.MarkTwrLines = true;
            var other = W.Spawn(world, "Other", W.Bandits, default);
            world.RunTicks(2);
            Assert.True(dialogue.FireEvent(world, other, listener, 1));
            world.RunTicks(2);
            Assert.Contains(world.TakeSaid(), line => line.Text == "All right?");

            for (int n = 0; n < 20; n++)
            {
                var traveller = W.Spawn(world, $"Traveller {n}", W.Bandits, default);
                world.RunTicks(2);
                Assert.True(dialogue.FireEvent(world, traveller, listener, 1));
                world.RunTicks(2);
            }
            Assert.Contains(world.TakeSaid(), line => line.Text == "Latest opening 19. · TWR");
            var recent = Render();
            Assert.DoesNotContain("· TWR", recent);
            Assert.Equal(20, recent.Split('\n').Count(row => row.StartsWith("Day ", StringComparison.Ordinal)));
            Assert.DoesNotContain("Mind the step.", recent);
            Assert.True(recent.IndexOf("Latest opening 19.", StringComparison.Ordinal) < recent.IndexOf("Latest opening 0.", StringComparison.Ordinal));
            using var anotherWorld = W.World();
            Assert.Equal("Squad Record", HeardLately.Append(anotherWorld, "Squad Record"));

            LwMod.Settings.HeardLately = false;
            Assert.Equal("Squad Record", Render());
        }
        finally { LwMod.Settings = settings; }
    }

    static IEnumerable<FcsRecord> Opening(string name, string text, bool marked)
    {
        var speaker = W.Rec("r-" + name, FcsRecordType.Character, name);
        var package = W.Rec(name + "-package", (FcsRecordType)73, name + " package");
        var root = W.Rec(name + "-root", (FcsRecordType)18, name + " root");
        string lineId = marked ? name + "-line-LivingWasteland.mod" : name + "-line";
        var line = W.Rec(lineId, (FcsRecordType)19, name + " opening");
        speaker.References["dialogue package"] = [new(package.StringId, 0, 0, 0)];
        package.References["dialogs"] = [new(root.StringId, 1, 0, 0)];
        root.References["lines"] = [new(line.StringId, 0, 0, 0)];
        root.Bools["monologue"] = true;
        line.Strings["text0"] = text;
        foreach (var node in new[] { root, line })
            node.Floats["chance permanent"] = node.Floats["chance temporary"] = 100;
        yield return speaker;
        yield return package;
        yield return root;
        yield return line;
        if (marked)
        {
            var effect = W.Rec(name + "-effect", (FcsRecordType)31, "TWR opening");
            effect.Ints["action name"] = Said;
            line.References["effects"] = [new(effect.StringId, 0, 0, 0)];
            yield return effect;
        }
    }
}

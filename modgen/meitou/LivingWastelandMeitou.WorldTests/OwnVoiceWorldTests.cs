using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Roadmap 2.198 (Meitou #4193, 2026-12-28): one gate guard said 12 of our lines in six minutes, as several people.
[Collection("settings")]
public sealed class OwnVoiceWorldTests
{
    internal const int Talk = 19103, Spoke = 19120, Sees = 72, Told = 73, Secret = 74, OtherSecret = 75;

    /// <summary>"Guard" has small talk on one event (it rests), a warning on another (it doesn't), and a line of each of two secrets.</summary>
    internal static (SimWorld World, DialogueSystem Talk, OwnVoiceSystem Voices) Gate(OwnVoiceSystem? voices = null, bool asksListener = false)
    {
        voices ??= new OwnVoiceSystem();
        var voice = W.Rec("r-Guard", FcsRecordType.Character, "Guard");
        var pack = W.Rec("gate-pack", (FcsRecordType)73, "Gate talk");
        voice.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [];
        var may = W.Rec("may-talk", (FcsRecordType)30, "our talk");
        may.Ints["condition name"] = Talk;
        if (asksListener) may.Ints["who"] = 1;                    // as the build writes it where a line always has a listener
        var said = W.Rec("has-spoken", (FcsRecordType)31, "spoke");
        said.Ints["action name"] = Spoke;
        var records = new List<FcsRecord> { voice, pack, may, said };
        foreach (var (ev, value, secret) in new[] { (Sees, 2, 0), (Told, 1, 0), (Secret, 211, 1), (OtherSecret, 221, 2) })
        {
            var root = W.Rec($"root-{ev}", (FcsRecordType)18, $"Chat {ev}");
            var line = W.Rec($"line-{ev}", (FcsRecordType)19, $"Line {ev}");
            pack.References["dialogs"].Add(new(root.StringId, ev, 0, 0));
            root.References["lines"] = [new(line.StringId, 0, 0, 0)];
            root.References["conditions"] = [new(may.StringId, value, 0, 0)];
            if (value != 1) line.References["effects"] = [new(said.StringId, secret, 0, 0)];
            root.Bools["monologue"] = true;
            root.Floats["chance temporary"] = root.Floats["chance permanent"] = 100;
            line.Floats["chance temporary"] = line.Floats["chance permanent"] = 100;
            line.Strings["text0"] = $"Words for {ev}.";
            records.AddRange([root, line]);
        }
        var talk = new DialogueSystem(W.Data(records), new DialogueSettings { AmbientEvents = true }) { Extensions = new SimulationExtensions() };
        talk.Extensions.DialogueConditions.Add(Talk, check => check.Matches(LwMod.TalkAllowed(check)));
        talk.Extensions.DialogueEffects.Add(Spoke, act => OwnVoiceSystem.Spoke(act.World, act.Speaker, act.Effect.Value));
        var world = W.World(talk, voices);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        return (world, talk, voices);
    }

    /// <summary>The pacer's quiet start runs from the first line anybody asks to say.</summary>
    internal static void Warm(SimWorld world, DialogueSystem talk, CharacterId who)
    {
        world.RunTicks(2);
        Assert.False(talk.FireEvent(world, who, world.Characters.IdOf(0), Told));
        world.RunTicks(700);
    }

    internal static bool Says(SimWorld world, DialogueSystem talk, CharacterId who, int ev)
    {
        world.RunTicks(300);                                // the last words are done, and the pacer's three seconds
        bool said = talk.FireEvent(world, who, world.Characters.IdOf(0), ev);
        world.RunTicks(12);
        return said;
    }

    [Fact]
    public void A_guard_who_has_had_their_say_waits_two_hours_and_a_colleague_does_not()
    {
        int amount = LwMod.Settings.Talk;
        LwMod.Settings.Talk = 100;
        try
        {
            var (world, talk, _) = Gate();
            using var closing = world;
            var guard = W.Spawn(world, "Guard", W.Bandits, Vector3.UnitX * 30);
            var other = W.Spawn(world, "Guard", W.Bandits, Vector3.UnitZ * 30);
            Warm(world, talk, guard);
            world.GameHours = 100;
            Assert.True(Says(world, talk, guard, Sees));
            Assert.False(Says(world, talk, guard, Sees));
            Assert.True(Says(world, talk, guard, Told));                                     // a warning doesn't wait
            Assert.True(Says(world, talk, other, Sees));
            Assert.True(TalkPacer.Exempt(() => Says(world, talk, guard, Sees)));             // nor does a line fired on purpose
            world.GameHours += VoiceMemory.RestHours + 0.1;
            Assert.True(Says(world, talk, guard, Sees));
        }
        finally { LwMod.Settings.Talk = amount; }
    }

    [Fact]
    public void Nobody_tells_two_secrets_and_a_save_keeps_the_one_they_told()
    {
        int amount = LwMod.Settings.Talk;
        LwMod.Settings.Talk = 100;
        try
        {
            var (world, talk, voices) = Gate();
            using var closing = world;
            var guards = Enumerable.Range(0, 24).Select(i => W.Spawn(world, "Guard", W.Bandits, new Vector3(30 + 3 * i, 0, 0))).ToList();
            Warm(world, talk, guards[0]);
            var told = guards.Select(g => (Says(world, talk, g, Secret), Says(world, talk, g, OtherSecret))).ToList();
            Assert.DoesNotContain((true, true), told);
            Assert.Contains((true, false), told);
            Assert.Contains((false, true), told);
            Assert.Contains((false, false), told);
            // once more: whoever told one still has that one, lasting id or not
            Assert.Equal(told, guards.Select(g => (Says(world, talk, g, Secret), Says(world, talk, g, OtherSecret))));

            using var save = new MemoryStream();
            voices.Write(save);
            save.Position = 0;
            var restored = new OwnVoiceSystem();
            restored.Read(save);
            Assert.Equal(voices.Voices.Kept, restored.Voices.Kept);
            if (LastingActors.Available) Assert.Equal(told.Count(t => t != (false, false)), restored.Voices.Kept.Count());
            restored.Read(new MemoryStream());                                               // a save from before this
            Assert.Empty(restored.Voices.Kept);
        }
        finally { LwMod.Settings.Talk = amount; }
    }
}

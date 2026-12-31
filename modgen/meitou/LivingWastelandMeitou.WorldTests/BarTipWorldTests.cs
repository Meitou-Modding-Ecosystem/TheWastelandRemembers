using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Population;
using Xunit;

// #4042's log: ten people in Guild & Quests' hall at Admag each gave a tip and nothing else, the Atlas kept them as heard "on the road", and one
// mod's request to leave its fighters alone filled 190 lines of the log.
[Collection("settings")]
public sealed class BarTipWorldTests
{
    const int Bar = 12, Tip = 27933;

    [Fact]
    public void After_a_tip_ordinary_talk_gets_its_turn_for_a_few_hours()
    {
        var speaker = W.Rec("r-Patron", FcsRecordType.Character, "Patron");
        var pack = W.Rec("pack", (FcsRecordType)73, "pack");
        speaker.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [];
        var told = W.Rec("told", (FcsRecordType)31, "told");
        List<FcsRecord> records = [speaker, pack, told];
        foreach (var (name, text, tip) in new[] { ("tip", "Buy armour in Heft.", true), ("talk", "Never bribe the nervous ones.", false) })
        {
            var root = W.Rec(name + "-root", (FcsRecordType)18, name);
            var line = W.Rec(name + "-line", (FcsRecordType)19, name);
            root.Bools["monologue"] = true;
            root.References["lines"] = [new(line.StringId, 0, 0, 0)];
            foreach (var node in new[] { root, line }) node.Floats["chance permanent"] = node.Floats["chance temporary"] = 100;
            line.Strings["text0"] = text;
            if (tip)
            {
                root.Ints["score bonus"] = 3;                                        // a tip asks for more, so it always ranked above plain talk
                var due = Condition();
                root.References["conditions"] = [new(due.StringId, 1, 0, 0)];
                line.References["effects"] = [new(told.StringId, 1, 0, 0)];
                records.Add(due);
            }
            pack.References["dialogs"].Add(new(root.StringId, Bar, 0, 0));
            records.AddRange([root, line]);
        }
        told.Ints["action name"] = Tip;
        var talk = new DialogueSystem(W.Data(records), new DialogueSettings { AmbientEvents = true }) { Extensions = new SimulationExtensions() };
        talk.Extensions.DialogueConditions[Tip] = check => check.Matches(TipTurns.Due(check.World, check.Subject));
        talk.Extensions.DialogueEffects.Add(Tip, act => TipTurns.Told(act.World, act.Target));
        using var world = W.World(talk);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var patrons = Enumerable.Range(0, 3).Select(n => W.Spawn(world, "Patron", W.Bandits, Vector3.UnitX * (20 + 20 * n))).ToList();
        world.RunTicks(2);

        Assert.Equal("Buy armour in Heft.", Says(patrons[0]));
        Assert.Equal("Never bribe the nervous ones.", Says(patrons[1]));
        while (!TipTurns.Due(world, leaf)) world.RunTicks(600);
        Assert.Equal("Buy armour in Heft.", Says(patrons[2]));

        string? Says(CharacterId who)
        {
            world.RunTicks(150);                                                     // the last one has finished
            Assert.True(talk.FireEvent(world, who, leaf, Bar));
            world.RunTicks(12);
            return talk.PublishSpeech().LastOrDefault(b => b.Speaker == who).Text;
        }
    }

    // The Rebirth start on the bench (2026-12-30): guards told their own slaves what the bars were saying, every hour or two.
    [SkippableTheory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]           // on the run in somebody's bar: they hear it like anyone
    [InlineData(0, false, true)]    // over somebody's shoulder on the way to the police (Bric3d's log, 2026-12-30)
    public void Nobody_gossips_to_a_slave_or_from_a_shoulder(byte slaveState, bool told, bool carried = false)
    {
        var speaker = W.Rec("r-Patron", FcsRecordType.Character, "Patron");
        var pack = W.Rec("pack", (FcsRecordType)73, "pack");
        var root = W.Rec("root", (FcsRecordType)18, "talk");
        var line = W.Rec("line", (FcsRecordType)19, "talk");
        speaker.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [new(root.StringId, Bar, 0, 0)];
        root.Bools["monologue"] = true;
        root.References["lines"] = [new(line.StringId, 0, 0, 0)];
        foreach (var node in new[] { root, line }) node.Floats["chance permanent"] = node.Floats["chance temporary"] = 100;
        line.Strings["text0"] = "Never bribe the nervous ones.";
        var data = W.Data([speaker, pack, root, line]);
        var talk = new DialogueSystem(data, new DialogueSettings { AmbientEvents = true }) { Extensions = new SimulationExtensions() };
        using var world = W.World(talk);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var patron = W.Spawn(world, "Patron", W.Bandits, Vector3.UnitX * 20);
        world.Characters.Cold(leaf.Slot)!.SlaveState = slaveState;
        world.Characters.Cold(leaf.Slot)!.SlaveOwner = slaveState > 0 ? W.Bandits : -1;
        if (carried) world.Characters.Cold(patron.Slot)!.CarriedBy = leaf;
        try
        {
            SquadMembershipWorldTests.fixtureSight = world.Sight;
            world.RunTicks(2);
            typeof(LwSystem).GetMethod("BarTalk", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(new LwSystem(null, talk, data), [world]);
            world.RunTicks(12);
        }
        finally { SquadMembershipWorldTests.fixtureSight = null; }
        Assert.Equal(told, talk.PublishSpeech().Any(b => b.Speaker == patron && b.Text == "Never bribe the nervous ones."));
    }

    static FcsRecord Condition()
    {
        var c = W.Rec("due", (FcsRecordType)31, "due");
        c.Ints["condition name"] = Tip;
        c.Ints["who"] = 1;
        return c;
    }

    [Fact]
    public void Talk_in_a_hall_just_past_the_town_edge_was_heard_in_that_town()
    {
        var at = new Vector3(5000, 0, 5000);
        var data = W.Data([W.Rec("town-admag", FcsRecordType.Town, "Admag")], [new TownPlacement("i-admag", "town-admag", at, null)]);
        float radius = data.Sites[0].Town.Radius;
        Assert.True(radius > 0);
        Assert.Equal("Admag", AtlasSystem.HeardAt(data, at));
        Assert.Equal(-1, data.TownAt(at + Vector3.UnitX * radius * 1.3f));            // the lookup the Atlas used to ask alone
        Assert.Equal("Admag", AtlasSystem.HeardAt(data, at + Vector3.UnitX * radius * 1.3f));
        Assert.Null(AtlasSystem.HeardAt(data, at + Vector3.UnitX * radius * 1.7f));   // the road
    }

    [Fact]
    public void A_mod_that_asks_for_many_people_is_named_once_in_the_log()
    {
        var log = LwMod.Log;
        List<string> lines = [];
        try
        {
            var rivals = new RivalsSystem(W.Data([]));
            using var world = W.World(rivals);
            world.RunTicks(1);
            LwMod.Log = lines.Add;
            for (int n = 0; n < 50; n++) Assert.True(WastelandApi.LeaveAlone($"Fighter {n}", "Bloodstamp", "ProvingGroundsMeitou"));
            Assert.True(WastelandApi.LeaveAlone("Zokaa", "Dust Bandits", "Another mod"));
            Assert.Equal(2, lines.Count(l => l.Contains("asked to leave", StringComparison.Ordinal)));
            Assert.True(rivals.LeftAlone.Covers("Fighter 49", "Bloodstamp"));
        }
        finally { LwMod.Log = log; }
    }
}

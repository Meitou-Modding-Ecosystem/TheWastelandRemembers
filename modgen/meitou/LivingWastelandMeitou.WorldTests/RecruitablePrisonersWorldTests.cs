using System.Numerics;
using System.Reflection;
using System.Text.Json;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using Xunit.Abstractions;

/// <summary>Our outlaws and "Recruitable Prisoners" (PZA, Discord, 2026-12-24; roadmap 2.164): the talk they borrow, and what changes once one of
/// them has joined the squad.</summary>
[Collection("settings")]
public sealed class RecruitablePrisonersWorldTests(ITestOutputHelper output)
{
    const string Talk = "51390-RecruitPrisoners.mod", Bare = "55622-RecruitPrisoners.mod", OtherMods = "1-Other.mod";

    static FcsRecord Person(string id, params (string List, string Target, int Value)[] refs)
    {
        var r = W.Rec(id, FcsRecordType.Character, id);
        foreach (var g in refs.GroupBy(x => x.List)) r.References[g.Key] = [.. g.Select(x => new FcsReference(x.Target, x.Value, 0, 0))];
        return r;
    }

    static string[] Refs(PopulationData data, string who, string list) => [.. data.Db.Find(who)!.GetReferences(list).Select(r => $"{r.TargetStringId}:{r.Values.Value0}")];

    [Fact]
    public void An_outlaw_and_their_second_borrow_only_that_mods_talk()
    {
        var data = W.Data(
        [
            Person("boss", ("dialogue package", Talk, 7), ("dialogue package", OtherMods, 0), ("dialogue", Bare, 3), ("race", "human", 0)),
            Person("orsa", ("dialogue package", "ours", 0)), Person("benna", ("dialogue package", "ours", 0)),
            Person("hask", ("dialogue package", "ours", 0)),
        ]);
        CampCode[] camps = [new(0, "Orsa", "orsa", "", [], Successor: new("Benna", "benna", ""), Captive: "boss"), new(1, "Hask", "hask", "", [])];
        var said = new List<string>();
        Assert.Equal(2, RecruitablePrisoners.Give(data.Db, camps, said.Add));
        Assert.Equal(2, RecruitablePrisoners.Give(data.Db, camps, said.Add));       // twice does no harm
        foreach (string who in new[] { "orsa", "benna" })
        {
            Assert.Equal(["ours:0", Talk + ":7"], Refs(data, who, "dialogue package"));
            Assert.Equal([Bare + ":3"], Refs(data, who, "dialogue"));
            Assert.Empty(Refs(data, who, "race"));
        }
        Assert.Equal(["ours:0"], Refs(data, "hask", "dialogue package"));
        Assert.Contains("2 of our outlaws", said[0]);
    }

    /// <summary>A squad's "dialog leader" is read instead of the leader's own talk, so the mod's talk goes there too (the real-world bench, 2026-12-27).</summary>
    [Fact]
    public void A_squad_that_speaks_for_its_leader_gets_the_talk_too()
    {
        FcsRecord Gang(string id, params (string List, string Target, int Value)[] refs)
        {
            var r = Person(id, refs); r.Type = (int)FcsRecordType.SquadTemplate; return r;
        }
        var data = W.Data([Person("boss", ("dialogue package", Talk, 7), ("dialogue", Bare, 3)), Person("orsa", ("dialogue package", "ours", 0)), Person("benna", ("race", "human", 0)),
            Gang("orsas", ("dialog leader", "gang", 0)), Gang("bennas", ("dialog squad", "gang", 0))]);
        Assert.Equal(2, RecruitablePrisoners.Give(data.Db, [new(0, "Orsa", "orsa", "orsas", [], Successor: new("Benna", "benna", "bennas"), Captive: "boss")], _ => { }));
        Assert.Equal(["gang:0", Talk + ":7"], Refs(data, "orsas", "dialog leader"));
        Assert.Empty(Refs(data, "bennas", "dialog leader"));       // hers speaks for the men only: she uses her own
        Assert.Equal([Talk + ":7"], Refs(data, "benna", "dialogue package"));
    }

    [Fact]
    public void Without_the_mod_nothing_changes()
    {
        var data = W.Data([Person("boss", ("dialogue package", OtherMods, 0)), Person("orsa", ("dialogue package", "ours", 0))]);
        var said = new List<string>();
        Assert.Equal(0, RecruitablePrisoners.Give(data.Db, [new(0, "Orsa", "orsa", "", [], Captive: "boss")], said.Add));
        Assert.Equal(["ours:0"], Refs(data, "orsa", "dialogue package"));
        Assert.Empty(said);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_who_joined_has_no_growing_price_and_no_contract(bool joined)
    {
        var settings = LwMod.Settings;
        var before = settings.GrowingBounties;
        try
        {
            settings.GrowingBounties = true;
            var outlaw = W.Rec("named-sayo", FcsRecordType.Character, "Sayo");
            outlaw.Ints["bounty amount"] = 1000;
            var camps = new OutlawCampsSystem([new CampCode(0, outlaw.Name, outlaw.StringId, "camp-template", [])], null, W.Data([outlaw], []));
            using var world = W.World(camps);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var actor = W.Spawn(world, "Sayo", joined ? W.Player : W.Bandits, Vector3.UnitX * 50);
            var cold = world.Characters.Cold(actor.Slot)!;
            cold.RecordId = outlaw.StringId;
            world.Uniques.Bind(outlaw.StringId, actor);
            cold.Bounties = new BountyLedger();
            var posted = cold.Bounties.Get(W.Bandits, "Shek Kingdom");
            posted.Amount = 1;
            world.RunTicks(320);
            Assert.Equal(joined, posted.Amount == 1);
            Assert.Equal(!joined, camps.StillWanted(world, outlaw.StringId));
        }
        finally { settings.GrowingBounties = before; }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void An_open_job_on_one_who_joined_says_so(int step)
    {
        const string id = "Contract ol_cull_contract";
        var prior = JobsPage.Details;
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [id] = new("Marta Cull", "Marta Cull", 900, ["United Cities"], ReportState: "Marta Cull killed by player", TargetRecord: "marta"),
        };
        try
        {
            using var world = W.World();
            world.Uniques.Bind("marta", W.Spawn(world, "Marta Cull", W.Player, Vector3.Zero));
            Assert.Equal("Marta Cull is in your squad now. Nobody pays for that, so dismiss the job", JobsPage.Row(world, new LwCore(), id, step).Objective);
        }
        finally { JobsPage.Details = prior; }
    }

    /// <summary>The real mod under a real build of ours: who has its talk, and whether one line of it takes them into the squad. Opt-in, since neither
    /// file is in the repo (TWR_GAME_DATA, TWR_TALK_MOD, TWR_RECRUIT_MOD).</summary>
    [SkippableFact]
    public void With_the_real_mod_every_outlaw_who_might_can_join()
    {
        if (Environment.GetEnvironmentVariable("TWR_RECRUIT_MOD") is not { Length: > 0 } theirs) throw new SkipException("set TWR_RECRUIT_MOD");
        string masters = Environment.GetEnvironmentVariable("TWR_GAME_DATA")!, ours = Environment.GetEnvironmentVariable("TWR_TALK_MOD")!;
        var order = new LoadOrder();
        foreach (string name in new[] { "gamedata.base", "Newwworld.mod", "Dialogue.mod", "rebirth.mod" }) order.Entries.Add(new LoadOrderEntry(name, Path.Combine(masters, name)));
        order.Entries.Add(new LoadOrderEntry("RecruitPrisoners.mod", theirs));
        order.Entries.Add(new LoadOrderEntry("LivingWasteland.mod", ours));
        var db = GameDatabase.Load(order);
        using var codes = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(ours)!, "lw_codes.json")));
        var camps = codes.RootElement.GetProperty("camps").Deserialize<List<CampCode>>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var dialogue = PopulationData.Create(db, []).Dialogue;
        int given = RecruitablePrisoners.Give(db, camps, output.WriteLine);

        // vanilla has captives who join too, so only a line of that mod's counts
        bool Joins(string who)
        {
            var seen = new HashSet<DialogueNode>();
            bool Leads(DialogueNode n) => seen.Add(n) && (n.Effects.Any(e => e.Action is DialogueActions.JoinSquadWithEdit or DialogueActions.JoinSquadFast) || n.Children.Any(Leads));
            return dialogue.SetFor(who, null, false, false, false).For(1).Where(n => n.StringId.EndsWith("-RecruitPrisoners.mod", StringComparison.Ordinal)).Any(Leads);
        }
        string[] silent = [.. camps.Where(c => !Joins(c.Character)).Select(c => c.Name).Order()];
        output.WriteLine($"{given} given; can't join: {string.Join(", ", silent)}");
        Assert.Equal(["Aldous Peel", "Aldric Roane", "Gammer Tuck", "Hask Morrow", "Hodd Crake", "Ilsa Hearthmourn", "Teshin Ro", "Ysolde Gorehollow"], silent);
        foreach (var c in camps.Where(c => c.Successor is not null)) Assert.Equal(Joins(c.Character), Joins(c.Successor!.Character));
    }
}

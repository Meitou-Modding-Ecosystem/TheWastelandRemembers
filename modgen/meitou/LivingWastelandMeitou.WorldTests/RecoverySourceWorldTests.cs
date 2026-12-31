using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Xunit;

// The test bench, 2026-12-23: Rennik Salt sat in the squad's cage, Brin Salt had taken the gang over, and nobody could ever be sent, because the
// game makes Brin only once their gang loads near the squad.
[Collection("settings")]
public sealed class RecoverySourceWorldTests
{
    static readonly SuccessorCode Brin = new("Brin Salt", "brin-t", "gang-t");

    [Theory]
    [InlineData("not made yet", true)]
    [InlineData("made and stored with the gang", true)]
    [InlineData("the gang was made without them", false)]
    [InlineData("dead", false)]
    public void A_successor_the_squad_never_met_can_send_for_the_captive(string how, bool sends)
    {
        var gang = W.Rec("gang-t", FcsRecordType.SquadTemplate, "Brin's gang");
        gang.References["leader"] = [new FcsReference("brin-t", 1, 0, 0)];
        gang.References["faction"] = [new FcsReference("dust", 0, 0, 0)];
        var data = W.Data([gang, W.Rec("brin-t", FcsRecordType.Character, "Brin Salt"), W.Rec("dust", FcsRecordType.Faction, "Dust Bandits")]);
        using var world = W.World(new LwSystem(null, null, data));
        int dust = data.FactionIndex("dust");
        var camp = new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1, TemplateId = "gang-t", Faction = dust, State = PlatoonState.Unloaded,
            Position = new Vector2(9000, 400) };
        if (how.Contains("with"))
        {
            camp.Stored = new StoredSquad { Name = "gang" };
            camp.Stored.Members.Add(new StoredMember(new CharacterCold { Name = "Bandit", RecordId = "man-t" }, Vector3.One, 0, true));
        }
        if (how.StartsWith("made")) world.Uniques.TryClaim("brin-t");
        if (how == "dead") { world.Uniques.TryClaim("brin-t"); world.Uniques.Died("brin-t", false, dust); }
        world.Platoons.Add(camp);

        Assert.Equal(sends, new PrisonerRecovery(data, null!, []).Source(world, Brin, dust, out var from));
        if (sends) Assert.Equal(new Vector2(9000, 400), from);
        Assert.Equal(how != "dead", PrisonerRecovery.IssuerSurvives(world, "brin-t", dust));     // the party sent isn't called back at once
    }
}

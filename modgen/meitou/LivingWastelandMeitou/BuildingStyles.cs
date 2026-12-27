using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Visitors say something about a Building Variety building in their own people's style, or one they can't stand (roadmap 2.113): a hiver at a
/// hive mound, a Tech Hunter at an Ancient Keep. One of a trading party or of a friendly campaign, once per party and outpost, about half the
/// time, at most once a day at an outpost, and only with a squadmate near enough to hear. The table is content/_own_bar.json.
/// </summary>
public sealed class BuildingStyles(PopulationData data, PopulationSystem? population) : ITickSystem
{
    const int Pass = 120, Offset = 75;
    const float Near = 1500, Earshot = 500;       // world units, a tenth of a metre: a mound can be seen from the gate, where traders stop

    readonly HashSet<(int Squad, int Town)> done = [];
    Dictionary<string, string>? styleOf;

    internal static void Register(ModContext context)
    {
        if (OwnBar.Table is not { Styles.Count: > 0, Remarks.Count: > 0 }) return;
        context.AddSystem("lw-building-styles", c => new BuildingStyles(c.Data, c.Find<PopulationSystem>()), SystemAnchor.End);
    }

    public void SlowWorld(World world)
    {
        if (world.Tick % Pass != Offset || !LwMod.Settings.BuildingStyleRemarks || LwMod.Settings.Talk <= 0 || world.Player.Faction < 0 ||
            LwDeeds.For(world) is not { } deeds || OwnBar.Table is not { Styles: { } styles, Remarks: { } remarks }) return;
        try { Look(world, deeds.Record, styles, remarks); }
        catch (Exception e) { LwMod.Log($"building styles: skipped a pass ({e.GetBaseException().Message})"); }
    }

    internal static string LastRemark(int town) => FormattableString.Invariant($"@style remark {town}");

    void Look(World world, SquadRecord record, Dictionary<string, List<string>> styles, List<StyleRemark> remarks)
    {
        styleOf ??= styles.SelectMany(s => s.Value.Select(b => (b, s.Key))).ToDictionary(p => p.b, p => p.Key, StringComparer.Ordinal);
        var sites = world.Buildings.All.Where(s => s.Owner == world.Player.Faction && s is { Complete: true, Destroyed: false, LevelPlacement: null, Town: > 0 } &&
            styleOf.ContainsKey(s.Record)).OrderBy(s => s.Id, StringComparer.Ordinal).ToLookup(s => s.Town);
        if (sites.Count == 0) return;
        if (world.Tick % (Pass * 100) == Offset) done.RemoveWhere(d => world.Squads.Find(d.Squad) is null);
        foreach (var here in sites)
        {
            if (world.Buildings.FindTown(here.Key) is not { } town || town.Owner != world.Player.Faction ||
                record.HasCrewStat(LastRemark(town.Number)) && world.GameHours - record.CrewStat(LastRemark(town.Number)) < 24) continue;
            if (Visitor(world, town, here, remarks) is not { } found) continue;
            done.Add((found.Cold.SquadId, town.Number));
            ulong roll = OwnBarRules.Roll(found.Cold.SquadId, town.Number, (long)world.GameHours);
            if (roll % 2 == 0 && !PlayTestShortcuts.CalledIn(world, found.Cold.SquadId)) continue;
            string line = found.Remark.Lines[(int)(roll / 2 % (ulong)found.Remark.Lines.Count)];
            Speech.Say(world, found.Who, line);
            _ = record.SetCrewStat(LastRemark(town.Number), world.GameHours);
            LogTally.Add("building style remarks");
            LwMod.Log($"building styles: {found.Cold.Name} of {data.Factions[found.Cold.Faction].Name} at {town.Name} ({found.Remark.Style}): \"{line}\"");
        }
    }

    (CharacterId Who, CharacterCold Cold, StyleRemark Remark)? Visitor(World world, PlayerTown town, IEnumerable<BuildSite> sites, List<StyleRemark> remarks)
    {
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Next[s].Dormant || table.Cold(s) is not
                { IsPlayer: false, Animal: null, InCombat: false, IsImprisoned: false, Medical: { Dead: false, Incapacitated: false } } cold ||
                cold.SquadId < 0 || done.Contains((cold.SquadId, town.Number)) || !cold.CarriedBy.IsNone ||
                cold.Faction < 0 || cold.Faction >= data.Factions.Count || !Visiting(world, cold, town)) continue;
            var id = table.IdOf(s);
            var at = table.Next[s].Position;
            var faction = data.Factions[cold.Faction];
            if (data.Relations.Get(cold.Faction, world.Player.Faction) <= WorldKinds.HostileRelation || !WorldKinds.CanShareNews(faction.Name, faction.Id) ||
                Speech.Wordless(world, id) || Speech.Speaking(world, id) || Sleep.Is(world, id) || CardTable.Busy(world, id) ||
                BathhouseGuests.Contains(world, cold.SquadId) || OtherModsPeople.Runs(world, cold)) continue;
            // the nearest first, so a hiver at the mound doesn't talk about the hall behind it
            foreach (var site in sites.Where(b => Flat(b.Position, at) <= Near * Near).OrderBy(b => Flat(b.Position, at)))
                if (OwnBarRules.RemarkFor(remarks, styleOf![site.Record], faction.BaseName, OwnBar.Metal(cold) ? "Skeleton" : EnglishNames.Race(cold.Race?.Name)) is { } remark &&
                    Heard(world, at)) return (id, cold, remark);
        }
        return null;
    }

    bool Visiting(World world, CharacterCold cold, PlayerTown town) => OutpostMemories.TraderIsVisiting(world, cold, town) ||
        world.Squads.Find(cold.SquadId) is { PlatoonId: >= 0 } squad && world.Platoons.Find(squad.PlatoonId)?.Campaign is { } campaign &&
        campaign.Target.PlayerTown == town.Number && population?.CampaignOf(campaign.CampaignId) is { IsHostile: false };

    static bool Heard(World world, Vector3 at)
    {
        for (int s = 0; s < world.Characters.HighWater; s++)
            if (Anniversaries.CanSpeak(world, s) is not null && Vector3.DistanceSquared(world.Characters.Next[s].Position, at) <= Earshot * Earshot) return true;
        return false;
    }

    static float Flat(Vector3 a, Vector3 b) => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);
}

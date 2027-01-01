using Meitou.Data.Gameplay;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal static class TownHeatSite
{
    internal static bool Inhabited(TownSite site) => site.Town.Type is
        TownType.Town or TownType.Village or TownType.Outpost or TownType.SlaveCamp or TownType.Military or TownType.Prison;

    // Village records whose people are long gone.
    static readonly HashSet<string> deserted = new(StringComparer.Ordinal) { "Dead Fishing Village", "Ghost Village" };

    /// <summary>A place with people going about their day, not a fort, a slave camp or a prison (SWEEP.md F37).</summary>
    internal static bool LivedIn(TownSite site) =>
        site.Town.Type is TownType.Town or TownType.Village or TownType.Outpost && !deserted.Contains(EnglishNames.Town(site.Record.Name));

    /// <summary>Whether a site goes by this name now or in its record, in the player's language or English (without base record ids).</summary>
    internal static bool NameMatches(TownSite site, string name, StringComparison how = StringComparison.Ordinal) =>
        string.Equals(site.Town.Name, name, how) || string.Equals(site.Record.Name, name, how) ||
        string.Equals(EnglishNames.Town(site.Town.Name), name, how) || string.Equals(EnglishNames.Town(site.Record.Name), name, how);

    /// <summary>Whether a site goes by this name: as shown or as its record has it, in the player's language or in English, or by the
    /// base TOWN record id behind the name (so a town an overhaul renamed keeps its listed name).</summary>
    internal static bool Named(TownSite site, string name, StringComparison how = StringComparison.Ordinal) =>
        NameMatches(site, name, how) || TownNames.RecordMatches(name, site.Record.Id) || TownNames.RecordMatches(name, site.Town.Id);

    /// <summary>Whether this faction holds the town, or does in one of the forms the game gives it after a takeover. The Traders Guild has shops in
    /// Heft and a town of its own elsewhere: Heft is never theirs. A town we don't know (another mod's) is anyone's.</summary>
    internal static bool CanHold(PopulationData data, string town, string faction, Func<int, string> nameOf)
    {
        bool known = false;
        for (int i = 0; i < data.Sites.Count; i++)
        {
            var site = data.Sites[i];
            if (!Named(site, town)) continue;
            known = true;
            if (i < data.SiteFactions.Count && nameOf(data.SiteFactions[i]) == faction) return true;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var forms = new Queue<TownData>([site.Record, site.Town]);
            while (forms.TryDequeue(out var form))
            {
                if (form.Faction is { } owner && data.FactionIndex(owner) is >= 0 and var who && nameOf(who) == faction) return true;
                foreach (var link in form.OverrideTown)
                    if (seen.Add(link.Id) && data.Db.Find(link.Id) is { } next) forms.Enqueue(TownData.From(next));
            }
        }
        return !known;
    }

    internal static bool Closed(PopulationData? data, int site) =>
        data is not null && site >= 0 && site < data.Sites.Count && !Inhabited(data.Sites[site]);

    // Unknown names can come from other mods. Only reject names and nodes that we can positively identify.
    internal static bool Closed(PopulationData? data, string town, string node = "")
    {
        if (data is null) return false;
        bool found = false, inhabitedName = false;
        foreach (var site in data.Sites)
        {
            if (node.Length > 0 && NewsSystem.NodeOf(site) == node) return !Inhabited(site);
            if (!Named(site, town)) continue;
            found = true;
            inhabitedName |= Inhabited(site);
        }
        return found && !inhabitedName;
    }
}

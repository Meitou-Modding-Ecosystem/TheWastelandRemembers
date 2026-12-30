using System.Reflection;
using Meitou.Data;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// "Recruitable Prisoners - with dialogue" (Workshop 726254871) hangs its talk on the vanilla characters. Our outlaws are characters of our own,
/// so none of them had a word to say in a cage (PZA, Discord, 2026-12-24; roadmap 2.164). When that mod is loaded, an outlaw and whoever takes
/// over from them get the references the mod put on the character they're made from, and so does their squad where it has talk for its leader: Kenshi
/// reads that instead of the leader's own, so without it the mod's talk never came up (the real-world bench, 2026-12-27). Nothing of the mod is copied into ours, and without it
/// nothing changes. Which outlaws never join, whoever asks, is decided one by one in the content (captive_talk).
/// </summary>
internal static class RecruitablePrisoners
{
    const string Theirs = "-RecruitPrisoners.mod";
    static readonly string[] Talk = ["dialogue package", "dialogue", "dialogue package player"];
    static readonly FieldInfo? references = typeof(GameRecord).GetField("_references", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>Gives the talk out; how many people have it now.</summary>
    internal static int Give(GameDatabase data, IEnumerable<CampCode> camps, Action<string> log)
    {
        int given = 0;
        foreach (var o in camps)
        {
            if (o.Captive is not { } source || data.Find(source) is not { } from) continue;
            var talk = Talk.SelectMany(list => from.GetReferences(list).Where(r => r.TargetStringId.EndsWith(Theirs, StringComparison.OrdinalIgnoreCase))
                .Select(r => (List: list, Ref: r))).ToList();
            if (talk.Count == 0) continue;
            foreach (var (who, squad) in new[] { (o.Character, o.Squad), (o.Successor?.Character, o.Successor?.Squad) })
            {
                if (who is null || data.Find(who) is not { } to) continue;
                if (Lists(to) is not { } own || squad is not null && data.Find(squad) is { } led && Lists(led) is null)
                {
                    log("recruitable prisoners: this Meitou keeps its records another way, so our outlaws stay silent in a cage");
                    return given;
                }
                foreach (var (list, r) in talk) Add(own, list, r);
                if (squad is not null && data.Find(squad) is { } gang && Lists(gang) is { } theirs && theirs.TryGetValue("dialog leader", out var said) && said.Count > 0)
                    foreach (var (_, r) in talk.Where(t => t.List == "dialogue package")) Add(theirs, "dialog leader", r);
                given++;
            }
        }
        if (given > 0) log($"recruitable prisoners: {given} of our outlaws and their seconds can be talked round in a cage");
        return given;
    }

    static OrderedDictionary<string, OrderedDictionary<string, ReferenceValues>>? Lists(GameRecord record) =>
        references?.GetValue(record) as OrderedDictionary<string, OrderedDictionary<string, ReferenceValues>>;

    static void Add(OrderedDictionary<string, OrderedDictionary<string, ReferenceValues>> lists, string list, GameReference r)
    {
        if (!lists.TryGetValue(list, out var targets)) lists[list] = targets = new(StringComparer.Ordinal);
        targets.TryAdd(r.TargetStringId, r.Values);
    }
}

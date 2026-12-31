using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public sealed partial class PrisonerCases
{
    internal sealed record CustodyBoard(IReadOnlyDictionary<CharacterId, CustodyRow> Rows);
    internal readonly record struct CustodyRow(Route Route, string Place, string Text);
    CustodyBoard? custodyBoard;

    internal CustodyBoard? CustodyStatus(World world)
    {
        if (cases.Count == 0) return custodyBoard = null;
        if (custodyBoard is { } previous && SameCustody(world, previous)) return previous;

        Dictionary<CharacterId, CustodyRow>? rows = null;
        foreach (var c in cases.Values)
        {
            var actor = CurrentCustody(world, c);
            if (actor.IsNone) continue;
            string status = c.Deal switch
            {
                Route.Lawful => UiLanguage.Text("Delivery agreed"),
                Route.LawfulPaid => UiLanguage.Text("Bounty paid"),
                Route.Ransom => UiLanguage.Text("Ransom reserved"),
                _ when c.Place is "" or "the wastes" => UiLanguage.Text("Held by your squad"),
                _ => UiLanguage.Format("Held near {0}", c.Place),
            };
            (rows ??= [])[actor] = new(c.Deal, c.Place, status);
        }
        return custodyBoard = rows is null ? null : new(rows);
    }

    bool SameCustody(World world, CustodyBoard previous)
    {
        int count = 0;
        foreach (var c in cases.Values)
        {
            var actor = CurrentCustody(world, c);
            if (actor.IsNone) continue;
            if (!previous.Rows.TryGetValue(actor, out var row) || row.Route != c.Deal || row.Place != c.Place) return false;
            count++;
        }
        return count == previous.Rows.Count;
    }

    static CharacterId CurrentCustody(World world, Case c)
    {
        if (c.Outcome != End.Open || world.Fixtures.Find(c.Cage) is not { Occupant.IsNone: false } cage ||
            world.Uniques.RecordOf(cage.Occupant) != c.Record || !world.Characters.TryResolveNext(cage.Occupant, out int slot) ||
            world.Characters.Cold(slot) is not { IsPlayer: false, Animal: null, Medical.Dead: false } captive ||
            PlayerCage(world, cage.Occupant, captive, cage) is null) return CharacterId.None;
        return cage.Occupant;
    }
}

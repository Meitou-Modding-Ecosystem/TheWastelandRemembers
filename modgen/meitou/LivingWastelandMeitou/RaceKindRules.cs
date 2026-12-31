// Exactly which race a line is about or said by (Living Wasteland only; no setting; built from a dialogue's "races" and "target_races" by
// content.Compiler.race_kinds).
//
// The game takes a race on a line as its whole race group: a line for a Hive Prince is a drone's too, and one about a Greenlander is said to
// a Scorchlander ("Soft, pale. Greenlanders are always so brief."). Found on the test bench. When the one spoken to is of another group, the
// game turns the line to somebody of the group in their squad, so there everyone of the group has to be the right race.
namespace LivingWasteland.MeitouMod;

public sealed partial record RaceKind(int Code, List<string> Only, List<string> Others)
{
    /// <summary>Whether a line for this kind fits <paramref name="race"/>, or, when that is of neither kind, their squad's races.</summary>
    public bool Fits(string? race, IEnumerable<string?> squad)
    {
        if (race is not null && Only.Contains(race)) return true;
        if (race is not null && Others.Contains(race)) return false;
        bool found = false;
        foreach (string? other in squad)
        {
            if (other is null) continue;
            if (Others.Contains(other)) return false;
            found |= Only.Contains(other);
        }
        return found;
    }
}

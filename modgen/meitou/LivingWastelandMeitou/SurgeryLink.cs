// Amputations (Workshop 3842289155, assembly OperatingTables): an operator takes a squadmate's arm or leg at an operating table, on purpose
// (to fit a prosthetic, say). The limb is lost all the same, but the town where it happened didn't take it: no scar there, and History says
// it was amputated. Recognised by where the patient lies, not by that mod's code: in a bed (HeldState.Bed) whose fixture is one of its two
// tables. Pure engine fields (Meitou 0.17+), so a later Amputations release with the same tables is still recognised.
using Meitou.Simulation;
using Meitou.Simulation.Locks;

namespace LivingWasteland.MeitouMod;

public static class SurgeryLink
{
    /// <summary>The Operating Table and the Skeleton Operating Bed (Amputations' records).</summary>
    public static readonly string[] Tables = ["1-OperatingTables.mod", "2-OperatingTables.mod"];

    /// <summary>Whether a character is lying on an operating table now, so a limb lost now was amputated.</summary>
    public static bool OnTable(World world, CharacterCold c)
    {
        try
        {
            return c.InSomething == HeldState.Bed && c.InWhat is { Length: > 0 } what &&
                world.Fixtures.Find(what) is { } table && Tables.Contains(table.RecordId);
        }
        catch { return false; }
    }
}

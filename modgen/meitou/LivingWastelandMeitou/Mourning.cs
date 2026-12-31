// Who has mourned whom. The game shows a body to those around it again every half hour, so somebody carrying a dead friend home to bury them told
// them to get up, damn you, 62 times in a day and a half (the test bench, 2026-12-30). A squadmate mourns a body once a day, and a body hears three
// of them. Not saved: after a load it may be said once more.
using System.Runtime.CompilerServices;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static class Mourning
{
    internal const double Hours = 24;
    internal const int Voices = 3;
    static readonly ConditionalWeakTable<World, List<(CharacterId Speaker, CharacterId Body, double At)>> said = new();

    internal static bool Due(World world, CharacterId speaker, CharacterId body)
    {
        if (!said.TryGetValue(world, out var list)) return true;
        lock (list)
        {
            int voices = 0;
            foreach (var (who, whom, at) in list)
                if (whom == body && world.GameHours - at < Hours && (who == speaker || ++voices >= Voices)) return false;
            return true;
        }
    }

    internal static void Said(World world, CharacterId speaker, CharacterId body)
    {
        var list = said.GetOrCreateValue(world);
        lock (list)
        {
            list.RemoveAll(s => world.GameHours - s.At >= Hours);
            list.Add((speaker, body, world.GameHours));
        }
    }
}

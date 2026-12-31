// One person, one voice (roadmap 2.198), the pure part. The engine part is OwnVoice.cs.

namespace LivingWasteland.MeitouMod;

/// <summary>Who has spoken lately and who has let which secret slip; no engine types, unit-tested.</summary>
public sealed class VoiceMemory
{
    /// <summary>Game hours somebody waits after a line of ours before the next they say unprompted on seeing the squad.</summary>
    public const double RestHours = 2;
    const int KeepsSpoken = 400, KeepsSecrets = 1000;

    readonly Dictionary<(string Id, string Name), double> spoke = [];
    readonly HashSet<string> spokenNames = new(StringComparer.Ordinal);
    readonly Dictionary<string, int> told = new(StringComparer.Ordinal);

    /// <summary>What the talk condition's value asks: 1 talk as before, 2 the speaker must have rested; tens: which secret the line is part of (0:
    /// none), hundreds: out of how many.</summary>
    public static (bool Rests, int Secret, int Of) Asks(int value) => (value % 10 == 2, value / 10 % 10, value / 100);

    public bool HasSpokenName(string name) => spokenNames.Count > 0 && spokenNames.Contains(name);

    public void Spoke(string id, string name, double hours)
    {
        if (spoke.Count >= KeepsSpoken)
        {
            foreach (var k in spoke.Where(p => !Fresh(p.Value, hours)).Select(p => p.Key).ToList()) spoke.Remove(k);
            spokenNames.Clear();
            foreach (var k in spoke.Keys) spokenNames.Add(k.Name);
        }
        spoke[(id, name)] = hours;
        spokenNames.Add(name);
    }

    static bool Fresh(double at, double hours) => hours >= at && hours - at < RestHours;

    public bool Rested(string id, string name, double hours) => !spoke.TryGetValue((id, name), out double at) || !Fresh(at, hours);

    /// <summary>The one secret of <paramref name="of"/> that <paramref name="key"/> keeps, from 1, or 0 for somebody with none (as many as keep
    /// each of the secrets). One they have told of stays theirs.</summary>
    public int SecretOf(string key, int of) => SecretOf(key.AsSpan(), of);

    internal int SecretOf(ReadOnlySpan<char> key, int of) =>
        told.Count > 0 && told.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(key, out int kept)
            ? kept
            : (int)((ulong)SquadRecord.StableHash(key) % (ulong)(of + 1));

    public void Told(string key, int secret)
    {
        if (secret <= 0) return;
        if (told.Count >= KeepsSecrets && !told.ContainsKey(key)) told.Remove(told.Keys.First());
        told[key] = secret;
    }

    /// <summary>The secrets told of by people with a lasting id, in one order: what a save keeps.</summary>
    public IEnumerable<(string Key, int Secret)> Kept =>
        told.Where(p => p.Key.StartsWith("actor:", StringComparison.Ordinal)).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (p.Key, p.Value));

    public void Clear()
    {
        spoke.Clear();
        spokenNames.Clear();
        told.Clear();
    }
}

// One person, one voice (roadmap 2.198; Meitou #4193: one gate guard said 12 of our lines in six minutes, as a believer, a doubter and an
// outlaw's sibling). Two rules on the lines people say unprompted when they see the squad: somebody who has just said one rests before the next,
// and everybody has at most one of the secrets their kind may keep. meitou_target.py writes both into the talk condition's value, so no line
// gains a condition (each is a point in Meitou's choice of line), and puts an effect on the lines that count as said.

using System.Runtime.CompilerServices;
using Meitou.Simulation;
using Meitou.Modding;

namespace LivingWasteland.MeitouMod;

/// <summary>Holds <see cref="VoiceMemory"/> for a world. Secrets told are saved; the short rest is not.</summary>
public sealed class OwnVoiceSystem : ITickSystem, IModSaveData, IStateHashed
{
    const int Format = 1;
    static readonly ConditionalWeakTable<World, OwnVoiceSystem> byWorld = new();
    World? seen;

    public VoiceMemory Voices { get; } = new();

    public static OwnVoiceSystem? For(World world) => byWorld.TryGetValue(world, out var s) ? s : null;

    public void SlowWorld(World world)
    {
        if (ReferenceEquals(seen, world)) return;
        seen = world;
        byWorld.AddOrUpdate(world, this);
    }

    /// <summary>Whether a line that asks for <paramref name="value"/> suits who says it, now. Only reads. The squad's own people don't rest: what
    /// they say has its own pace.</summary>
    internal static bool Suits(World world, CharacterId speaker, int value)
    {
        var (rests, secret, of) = VoiceMemory.Asks(value);
        if (!rests && secret == 0 || For(world)?.Voices is not { } voices || !world.Characters.TryResolveNext(speaker, out int slot)
            || world.Characters.Cold(slot) is not { } cold) return true;
        if (rests && !TalkPacer.Exempting && !cold.IsPlayer && voices.HasSpokenName(cold.Name) &&
            !voices.Rested(speaker.ToString(), cold.Name, world.GameHours)) return false;
        if (secret == 0) return true;
        Span<char> keyBuffer = stackalloc char[128];
        int secretOf = GossipLink.TryFormatKey(speaker, cold, keyBuffer, out int written)
            ? voices.SecretOf(keyBuffer[..written], of)
            : voices.SecretOf(GossipLink.Key(world, speaker), of);
        return secretOf == secret;
    }

    /// <summary>A line of ours is said (its effect, or a rumour's). Whoever lets a secret slip gets a lasting id, so it's still theirs after a save.</summary>
    internal static void Spoke(World world, CharacterId speaker, int secret)
    {
        if (For(world)?.Voices is not { } voices || !world.Characters.TryResolveNext(speaker, out int slot)
            || world.Characters.Cold(slot) is not { } cold) return;
        voices.Spoke(speaker.ToString(), cold.Name, world.GameHours);
        if (secret <= 0) return;
        if (LastingActors.Of(cold) == 0) LastingActors.Grant(world, speaker);
        voices.Told(GossipLink.Key(world, speaker), secret);
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        var kept = Voices.Kept.ToList();
        w.Write(Format);
        w.Write(kept.Count);
        foreach (var (key, secret) in kept) { w.Write(key); w.Write(secret); }
    }

    public void Read(Stream stream)
    {
        Voices.Clear();
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (stream.Position >= stream.Length || r.ReadInt32() != Format) return;
        for (int n = r.ReadInt32(); n > 0; n--) Voices.Told(r.ReadString(), r.ReadInt32());
    }

    public void Hash(ref StateHasher h)
    {
        foreach (var (key, secret) in Voices.Kept) { h.Add(SquadRecord.StableHash(key)); h.Add(secret); }
    }
}

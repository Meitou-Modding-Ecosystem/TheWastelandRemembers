using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Every line TWR puts over a character's head on its own goes through <see cref="Say"/>, which never talks over someone already
/// speaking: a vanilla dialogue bubble (<see cref="DialogueSystem.PublishSpeech"/>) or an unexpired <c>World.Bark</c>, ours or another
/// mod's (Reflection's fight replies are one; a second <c>Bark</c> on the same character would replace the first). A busy speaker's line
/// is held and said once they are quiet, for up to <see cref="HoldSeconds"/>, then dropped. Roadmap 2.56.
/// Lines the player asked for (a keepsake used from the inventory) still go straight to <c>World.Bark</c>.
/// </summary>
public static class Speech
{
    /// <summary>A message to the player in the game's language (<see cref="LineLanguage.Shown(string)"/>): the mod builds it in English.</summary>
    public static void PostShown(this World world, string message) => world.Post(LineLanguage.Shown(message));

    const string RoadPrefix = "Word on the road: ";

    /// <summary>A "Word on the road" or background world-event message, skipped when those alerts are turned off (Strawma's setting, public #75).
    /// <paramref name="keep"/>: nothing else in the game tells of it, so with the alerts off it goes into History.</summary>
    public static void PostRoadAlert(this World world, string message, bool keep = false)
    {
        if (LwMod.Settings.RoadAlerts) { world.PostShown(message); return; }
        if (!keep || LwDeeds.For(world) is not { } deeds) return;
        if (message.StartsWith(RoadPrefix, StringComparison.Ordinal)) message = char.ToUpperInvariant(message[RoadPrefix.Length]) + message[(RoadPrefix.Length + 1)..];
        deeds.Record.Note(message, world.GameHours, "the road");
    }

    /// <summary>How long a held line waits for its speaker to fall quiet before it is dropped.</summary>
    public const double HoldSeconds = 15;   // a long line's bubble lasts about 14 s

    sealed class Held
    {
        public readonly List<(CharacterId Who, string Line, long Until)> Lines = [];
        public DialogueSystem? Talk;
        public bool TalkLooked;
    }

    static readonly ConditionalWeakTable<World, Held> held = new();
    static readonly FieldInfo? barks = typeof(World).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly Func<World, Dictionary<CharacterId, (string Text, long Until)>?>? getBarks = BindBarks();

    static Func<World, Dictionary<CharacterId, (string Text, long Until)>?>? BindBarks()
    {
        if (barks is null || barks.FieldType != typeof(Dictionary<CharacterId, (string Text, long Until)>)) return null;
        var world = System.Linq.Expressions.Expression.Parameter(typeof(World), "world");
        return System.Linq.Expressions.Expression.Lambda<Func<World, Dictionary<CharacterId, (string Text, long Until)>?>>(
            System.Linq.Expressions.Expression.Field(world, barks), world).Compile();
    }

    /// <summary>Says <paramref name="line"/> over <paramref name="who"/> now if they are quiet; otherwise holds it. Returns whether it was said now.</summary>
    public static bool Say(World world, CharacterId who, string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        line = LineLanguage.Shown(line);
        if (Wordless(world, who))
        {
            Log(world, $"speech: a speaker with no words said nothing ({line})");
            return false;
        }
        if (!Speaking(world, who))
        {
            world.Bark(who, line);
            return true;
        }
        var h = held.GetOrCreateValue(world);
        h.Lines.RemoveAll(l => l.Who == who);      // one held line per speaker: the newest
        h.Lines.Add((who, line, world.Tick + (long)Math.Ceiling(HoldSeconds / world.TickSeconds)));
        Log(world, $"speech: held a line for a speaker already talking ({line})");
        return false;
    }

    /// <summary>Someone who only makes noises, a recruit included, an NPC with no lines in the base game (<see cref="WorldKinds.NeverSpeaks"/>), or a
    /// child (<see cref="Children"/>): what we write is for grown-ups to say.</summary>
    internal static bool Wordless(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int slot) && world.Characters.Cold(slot) is { } cold &&
        (WorldKinds.NeverSpeaks(cold.RecordId, cold.IsPlayer) || Children.Is(world, world.Characters.IdOf(slot), cold));

    /// <summary>Says the held lines whose speakers are now quiet and drops those that waited too long. Called once a tick (lw-state).</summary>
    public static void Flush(World world)
    {
        if (!held.TryGetValue(world, out var h) || h.Lines.Count == 0) return;
        for (int i = h.Lines.Count - 1; i >= 0; i--)
        {
            var (who, line, until) = h.Lines[i];
            if (!world.Characters.TryResolveNext(who, out int slot) || world.Characters.Cold(slot) is null)
            {
                h.Lines.RemoveAt(i);
                continue;
            }
            if (!Speaking(world, who))
            {
                world.Bark(who, line);
                h.Lines.RemoveAt(i);
            }
            else if (world.Tick >= until)
            {
                h.Lines.RemoveAt(i);
                Log(world, $"speech: dropped a line, the speaker kept talking ({line})");
            }
        }
    }

    /// <summary>The lines waiting for their speakers (tests).</summary>
    public static int HeldCount(World world) => held.TryGetValue(world, out var h) ? h.Lines.Count : 0;

    /// <summary>Whether <paramref name="who"/> has an unexpired <c>World.Bark</c> up, ours or another mod's. A dialogue line hides it: on entering a town
    /// ours came up one tick after Living Voices' over the same head, and only the answer to theirs was seen (the real-world bench, 2026-12-27).</summary>
    internal static bool Barking(World world, CharacterId who)
    {
        var up = getBarks is not null ? getBarks(world) : barks?.GetValue(world) as Dictionary<CharacterId, (string Text, long Until)>;
        return up is not null && up.TryGetValue(who, out var bark) && bark.Until > world.Tick;
    }

    /// <summary>Whether <paramref name="who"/> has a dialogue bubble or an unexpired bark up.</summary>
    public static bool Speaking(World world, CharacterId who)
    {
        if (Barking(world, who)) return true;
        var h = held.GetOrCreateValue(world);
        if (!h.TalkLooked)
        {
            h.Talk = world.Systems.OfType<DialogueSystem>().FirstOrDefault();
            h.TalkLooked = true;
        }
        if (h.Talk is null) return false;
        foreach (var bubble in h.Talk.PublishSpeech())
            if (bubble.Speaker == who && !string.IsNullOrWhiteSpace(bubble.Text)) return true;
        return false;
    }

    static void Log(World world, string message)
    {
        if (LwMod.Settings.LogChanges) LwMod.Log(message);
    }
}

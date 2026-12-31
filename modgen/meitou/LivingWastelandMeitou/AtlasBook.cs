// The Atlas's pure parts (no engine types, compiled by the tests too): which gossip line a speech bubble is, what the squad has heard about
// whom and where, and the pages the Atlas tab shows. Atlas.cs feeds it from the world.
using System.Text.RegularExpressions;

namespace LivingWasteland.MeitouMod;

public sealed record AtlasPlace(string Region = "", string Known = "", List<string>? Explored = null);

public sealed record AtlasPerson(string? Id = null, string Epithet = "", string? Place = null, string? Region = null, string About = "",
    string? WantedFor = null, bool Hidden = false, string? Vague = null, bool Outlaw = false, bool Cave = false);

/// <summary>A line heard: what was said, where, when (game hours).</summary>
public sealed record Heard(string Text, string Place, double Hours);

internal sealed record LastKnownPlace(string Identity, float X, float Z, string Town, double Hours, bool Reported)
{
    /// <summary>"Last seen near Bast, today."; <paramref name="from"/> says it better where it's known ("north-east of Bast").</summary>
    internal string Line(double now, string? from = null)
    {
        int days = (int)Math.Max(0, Math.Floor((now - Hours) / 24));
        string age = days switch { 0 => "today", 1 => "a day ago", 2 => "two days ago", _ => $"{days} days ago" };
        string where = from ?? (Town.Length > 0 ? $"near {Town}" : "out in the wilds");
        return $"{(Reported ? "Last reported" : "Last seen")} {where}, {age}.";
    }
}

/// <summary>Tells which gossip template a said line is (a template's /TOKEN/ stands for any text), and whom it is about.</summary>
public sealed class AtlasMatcher
{
    readonly Dictionary<string, List<(Regex Re, string Subject, string? English)>> byStart = new(StringComparer.Ordinal);
    readonly List<(Regex Re, string Subject, string? English)> loose = [];
    const int Key = 10;

    public AtlasMatcher(IEnumerable<(string Subject, string Template)> templates) : this(templates.Select(t => (t.Subject, t.Template, (string?)null))) { }

    /// <summary>With the English line each translated one stands for (null for a line that is English already).</summary>
    public AtlasMatcher(IEnumerable<(string Subject, string Template, string? English)> templates)
    {
        foreach (var (subject, template, english) in templates)
        {
            var parts = Regex.Split(template, @"/[A-Z][A-Z0-9_]*/");
            var re = new Regex("^" + string.Join("(.+?)", parts.Select(Regex.Escape)) + "$", RegexOptions.CultureInvariant);
            if (parts[0].Length >= Key)
            {
                string k = parts[0][..Key];
                if (!byStart.TryGetValue(k, out var list)) byStart[k] = list = [];
                list.Add((re, subject, english));
            }
            else loose.Add((re, subject, english));
        }
    }

    /// <summary>The subject ("" for none) of the gossip line <paramref name="said"/>, or null when it is not one of ours.</summary>
    public string? Match(string said) => Match(said, out _);

    /// <summary>And the text to look for names in: ours are in English, so a translated line answers with the English one it stands for.</summary>
    public string? Match(string said, out string named)
    {
        named = said;
        said = said.Trim();
        if (said.Length >= Key && byStart.TryGetValue(said[..Key], out var list))
            foreach (var (re, subject, english) in list)
                if (re.IsMatch(said)) { named = english ?? said; return subject; }
        foreach (var (re, subject, english) in loose)
            if (re.IsMatch(said)) { named = english ?? said; return subject; }
        return null;
    }
}

/// <summary>What the squad knows from listening: heard lines by person and by place (the newest few each), and whom it has met.</summary>
public sealed class AtlasBook
{
    public const int Keep = 5;
    const int PlacesTag = 0x4C574B50;
    readonly SortedDictionary<string, List<Heard>> about = new(StringComparer.Ordinal);
    readonly SortedDictionary<string, int> heardCount = new(StringComparer.Ordinal);
    readonly SortedSet<string> met = new(StringComparer.Ordinal);
    readonly SortedDictionary<string, Heard> seen = new(StringComparer.Ordinal);    // person -> where and when the squad last saw them (Text unused)
    readonly SortedDictionary<string, LastKnownPlace> knownPlaces = new(StringComparer.Ordinal);

    internal void Locate(string key, LastKnownPlace place) => knownPlaces[key] = place;
    internal LastKnownPlace? Position(string key, string identity) =>
        knownPlaces.TryGetValue(key, out var place) && place.Identity == identity ? place : null;

    /// <summary>Notes that the squad saw a person at a place (the latest sighting is kept).</summary>
    public void Saw(string person, string place, double hours) => seen[person] = new Heard("", place, hours);
    public Heard? LastSeen(string person) => seen.TryGetValue(person, out var h) ? h : null;

    public IReadOnlyList<Heard> Of(string key) => about.TryGetValue(key, out var l) ? l : [];
    public int CountOf(string key) => heardCount.TryGetValue(key, out int n) ? n : 0;
    public bool Met(string person) => met.Contains(person);
    public bool Meet(string person) => met.Add(person);

    /// <summary>Notes a line under a key (a person's or a place's name); false when it was already the newest there.</summary>
    public bool Note(string key, Heard h)
    {
        if (!about.TryGetValue(key, out var list)) about[key] = list = [];
        if (list.Any(x => x.Text == h.Text)) return false;
        list.Add(h);
        if (list.Count > Keep) list.RemoveAt(0);
        heardCount[key] = CountOf(key) + 1;
        return true;
    }

    /// <summary>As <see cref="Note"/>, for an answer to the squad's own question: once is enough for a page. A hidden boss stays a rumour until heard of
    /// as often as ever.</summary>
    public bool Told(string person, Heard h, bool hidden)
    {
        bool news = Note(person, h);
        if (hidden || CountOf(person) >= 2) return news;
        heardCount[person] = 2;
        return true;
    }

    /// <summary>Whether <paramref name="text"/> names <paramref name="name"/> as a whole name ("Rennik Salt", not "Seto" in "Setown").</summary>
    public static bool NamedIn(string text, string name)
    {
        if (name.Length == 0) return false;
        for (int i = text.IndexOf(name, StringComparison.Ordinal); i >= 0; i = text.IndexOf(name, i + 1, StringComparison.Ordinal))
        {
            bool before = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            int end = i + name.Length;
            bool after = end == text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after) return true;
        }
        return false;
    }

    /// <summary>The names a line speaks of: whole names, and the longest where one holds another ("Holy Nation Outlaws" isn't news of the Holy
    /// Nation, "Barkeeps" isn't Bark, the Bastion isn't Bast).</summary>
    public static List<string> NamesIn(string text, IEnumerable<string> names)
    {
        var found = new List<string>();
        foreach (var name in names.Where(n => text.Contains(n, StringComparison.Ordinal)).Distinct().OrderByDescending(n => n.Length))
        {
            if (!NamedIn(text, name)) continue;
            found.Add(name);
            text = text.Replace(name, new string('\0', name.Length), StringComparison.Ordinal);
        }
        return found;
    }

    /// <summary>How much the squad knows of a person: 0 nothing, 1 a blur (hidden people after one rumour), 2 known, 3 met.</summary>
    public int Level(string name, AtlasPerson p, bool placeKnown)
    {
        if (Met(name)) return 3;
        int n = CountOf(name);
        if (p.Hidden) return n >= 3 ? 2 : n >= 1 ? 1 : 0;             // a hidden boss: a blur after one rumour, known after three
        return n >= 2 || placeKnown ? 2 : 0;                           // anyone else: listed once heard of twice, or once their town is known
    }

    /// <summary>Whether a page that isn't theirs may name them: a hidden boss only once the squad knows who they are.</summary>
    public bool MayName(string name, AtlasPerson p) => !p.Hidden || Level(name, p, false) >= 2;

    public void Write(BinaryWriter w)
    {
        w.Write(2);
        w.Write(about.Count);
        foreach (var (k, list) in about)
        {
            w.Write(k);
            w.Write(CountOf(k));
            w.Write(list.Count);
            foreach (var h in list) { w.Write(h.Text); w.Write(h.Place); w.Write(h.Hours); }
        }
        w.Write(met.Count);
        foreach (var m in met) w.Write(m);
        w.Write(seen.Count);
        foreach (var (k, h) in seen) { w.Write(k); w.Write(h.Place); w.Write(h.Hours); }
        if (knownPlaces.Count == 0) return;
        w.Write(PlacesTag);
        w.Write(knownPlaces.Count);
        foreach (var (key, p) in knownPlaces)
        {
            w.Write(key); w.Write(p.Identity); w.Write(p.X); w.Write(p.Z);
            w.Write(p.Town); w.Write(p.Hours); w.Write(p.Reported);
        }
    }

    public void Read(BinaryReader r)
    {
        about.Clear(); heardCount.Clear(); met.Clear(); seen.Clear(); knownPlaces.Clear();
        int format = r.BaseStream.Position >= r.BaseStream.Length ? 0 : r.ReadInt32();
        if (format is not (1 or 2)) return;
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            string k = r.ReadString();
            heardCount[k] = r.ReadInt32();
            var list = about[k] = [];
            for (int i = r.ReadInt32(); i > 0; i--) list.Add(new Heard(r.ReadString(), r.ReadString(), r.ReadDouble()));
        }
        for (int n = r.ReadInt32(); n > 0; n--) met.Add(r.ReadString());
        if (format >= 2) for (int n = r.ReadInt32(); n > 0; n--) { string k = r.ReadString(); seen[k] = new Heard("", r.ReadString(), r.ReadDouble()); }
        if (r.BaseStream.Length - r.BaseStream.Position >= 8 && r.ReadInt32() == PlacesTag)
            for (int n = r.ReadInt32(); n > 0; n--)
                knownPlaces[r.ReadString()] = new LastKnownPlace(r.ReadString(), r.ReadSingle(), r.ReadSingle(),
                    r.ReadString(), r.ReadDouble(), r.ReadBoolean());
    }

    public int HashCount => about.Count * 31 + met.Count;

    /// <summary>"at Squin, day 41" for a heard line.</summary>
    public static string When(Heard h) => $"{h.Place}, day {GameDay.FromHours(h.Hours)}";
}

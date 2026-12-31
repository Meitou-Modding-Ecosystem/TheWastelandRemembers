using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// The English name behind a name in the player's language. A translated game renames the records ("Dust Bandits" is "Bandidos de la
/// Polvareda" in Spanish), and what the player sees and what the save keeps are those names. Our rules and data are written in English, so
/// every rule that knows a people, a town, a race or a person by name asks here first (a player's save, Meitou #3465, 2026-12-23: no kill
/// title that counts one people's dead, no war talk and no rival willing to join in any language but English). A name nobody translated
/// comes back as it is.
/// </summary>
public static class EnglishNames
{
    static volatile Dictionary<string, string> factions = [], towns = [], races = [], people = [];

    [return: NotNullIfNotNull(nameof(shown))] public static string? Faction(string? shown) => Of(factions, shown);
    [return: NotNullIfNotNull(nameof(shown))] public static string? Town(string? shown) => Of(towns, shown);
    [return: NotNullIfNotNull(nameof(shown))] public static string? Race(string? shown) => Of(races, shown);
    [return: NotNullIfNotNull(nameof(shown))] public static string? Person(string? shown) => Of(people, shown);

    public static void LearnFactions(IEnumerable<(string Shown, string English)> names) => factions = With(factions, names);
    public static void LearnTowns(IEnumerable<(string Shown, string English)> names) => towns = With(towns, names);
    public static void LearnRaces(IEnumerable<(string Shown, string English)> names) => races = With(races, names);
    public static void LearnPeople(IEnumerable<(string Shown, string English)> names) => people = With(people, names);

    /// <summary>The English names of the towns or people that a text in the player's language names, of those in <paramref name="english"/>.</summary>
    public static List<string> TownsIn(string text, IReadOnlyCollection<string> english) => NamedIn(text, english, towns);
    public static List<string> PeopleIn(string text, IReadOnlyCollection<string> english) => NamedIn(text, english, people);

    static List<string> NamedIn(string text, IReadOnlyCollection<string> english, Dictionary<string, string> names)
    {
        var wanted = new HashSet<string>(english, StringComparer.Ordinal);
        var shown = new HashSet<string>(english, StringComparer.Ordinal);
        foreach (var (name, original) in names) if (wanted.Contains(original)) shown.Add(name);
        var found = new List<string>();
        foreach (var name in AtlasBook.NamesIn(text, shown))
            if ((wanted.Contains(name) ? name : names[name]) is var original && !found.Contains(original)) found.Add(original);
        return found;
    }

    static string? Of(Dictionary<string, string> names, string? shown) => shown is null ? null : names.GetValueOrDefault(shown, shown);

    /// <summary>The names known so far and the new ones. A shown name that is also some record's English name stands for that record, and of
    /// two records shown alike the first one counts.</summary>
    internal static Dictionary<string, string> With(Dictionary<string, string> known, IEnumerable<(string Shown, string English)> names)
    {
        List<(string Shown, string English)> all = [.. names];
        var english = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in all) english.Add(name.English);
        Dictionary<string, string> fresh = new(StringComparer.Ordinal);
        foreach (var (shown, original) in all)
            if (shown.Length > 0 && original.Length > 0 && !english.Contains(shown)) fresh.TryAdd(shown, original);
        if (fresh.Count == 0) return known;
        var result = new Dictionary<string, string>(known, StringComparer.Ordinal);
        foreach (var (shown, original) in fresh) result[shown] = original;
        return result;
    }
}

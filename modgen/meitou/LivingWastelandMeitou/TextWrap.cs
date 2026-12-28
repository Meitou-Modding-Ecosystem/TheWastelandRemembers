namespace LivingWasteland.MeitouMod;

// Breaks a text into the window's lines. Japanese and Chinese have no spaces between words and their letters are about twice as wide, so a
// line may break between any two of those and each counts as two.
public static class TextWrap
{
    /// <summary>
    /// A row's width shared out between buttons that need <paramref name="needs"/>: even shares, but one that needs more gets it from those with
    /// room to spare. When they need more than there is, each gives up the same part.
    /// </summary>
    internal static float[] Shares(float[] needs, float row)
    {
        float all = needs.Sum(), even = row / needs.Length;
        if (all >= row) return [.. needs.Select(n => n * row / all)];
        float over = needs.Sum(n => Math.Max(0, n - even)), spare = needs.Sum(n => Math.Max(0, even - n));
        return [.. needs.Select(n => n >= even ? n : even - (spare > 0 ? (even - n) * over / spare : 0))];
    }

    /// <summary>What to multiply a text's size by so <paramref name="text"/> pixels fit a button <paramref name="width"/> wide with a little air (0 = not measured).</summary>
    internal static float FitScale(float text, float width)
    {
        float room = width * 0.92f;
        if (text <= room || room <= 0) return 1;
        return Math.Max(0.6f, MathF.Floor(room / text * 20) / 20);
    }

    /// <summary>Marks that must not start a line.</summary>
    const string Closing = "。、，．！？：；）」』】》〉…ー々";

    /// <summary>Marks that must not end a line.</summary>
    const string Opening = "（「『【《〈";

    /// <summary>The width of a text in ordinary letters: a Chinese, Japanese or Korean one counts two.</summary>
    public static int Width(string text)
    {
        int width = text.Length;
        foreach (char c in text) if (Wide(c)) width++;
        return width;
    }

    /// <summary>How many ordinary letters of this text fit in <paramref name="room"/>, when all of it takes <paramref name="measured"/>.</summary>
    public static int Letters(string text, float measured, float room) =>
        measured <= room ? Math.Max(1, Width(text)) : Math.Max(1, (int)(Width(text) * room / measured * 0.95f));

    /// <summary>The text in lines of at most <paramref name="width"/> letters (a longer word keeps its own line), the last one of
    /// <paramref name="max"/> ending in " ..." when there is more.</summary>
    public static List<string> Lines(string text, int width, int max)
    {
        var lines = new List<string>();
        var line = new System.Text.StringBuilder();
        int used = 0, spaces = 0;
        foreach (var word in text.Split(' '))
        {
            spaces++;
            if (word.Length == 0) continue;
            bool first = true;
            foreach (var piece in Pieces(word))
            {
                int size = Width(piece), gap = first && line.Length > 0 ? spaces : 0;                     // a row's parts stay apart
                if (line.Length > 0 && used + gap + size > width) { lines.Add(line.ToString()); line.Clear(); used = gap = 0; }
                line.Append(' ', gap);
                line.Append(piece);
                used += gap + size;
                first = false;
            }
            spaces = 0;
        }
        if (line.Length > 0) lines.Add(line.ToString());
        if (lines.Count > max) { lines = lines.Take(max).ToList(); lines[^1] += " ..."; }
        return lines;
    }

    /// <summary>A word cut where a line may break inside it: around each Japanese or Chinese letter, marks kept with the letter they belong to.</summary>
    static IEnumerable<string> Pieces(string word)
    {
        int start = 0;
        for (int i = 1; i < word.Length; i++)
        {
            char before = word[i - 1], after = word[i];
            if (!(Unspaced(before) || Unspaced(after)) || Closing.Contains(after) || Opening.Contains(before)) continue;
            yield return word[start..i];
            start = i;
        }
        yield return word[start..];
    }

    static bool Unspaced(char c) => c is >= '\u3000' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uFF00' and <= '\uFF60';

    static bool Wide(char c) => Unspaced(c) || c is >= '\uAC00' and <= '\uD7A3';
}

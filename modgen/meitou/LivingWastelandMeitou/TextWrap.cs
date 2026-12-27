namespace LivingWasteland.MeitouMod;

// Breaks a text into the window's lines. Japanese and Chinese have no spaces between words and their letters are about twice as wide, so a
// line may break between any two of those and each counts as two.
public static class TextWrap
{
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

    /// <summary>The text in lines of at most <paramref name="width"/> letters (a longer word keeps its own line), the last one of
    /// <paramref name="max"/> ending in " ..." when there is more.</summary>
    public static List<string> Lines(string text, int width, int max)
    {
        var lines = new List<string>();
        var line = new System.Text.StringBuilder();
        int used = 0;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool first = true;
            foreach (var piece in Pieces(word))
            {
                int size = Width(piece), gap = first && line.Length > 0 ? 1 : 0;
                if (line.Length > 0 && used + gap + size > width) { lines.Add(line.ToString()); line.Clear(); used = gap = 0; }
                if (gap > 0) line.Append(' ');
                line.Append(piece);
                used += gap + size;
                first = false;
            }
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

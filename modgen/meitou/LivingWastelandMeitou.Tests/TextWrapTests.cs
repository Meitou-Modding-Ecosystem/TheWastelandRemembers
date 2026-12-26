using LivingWasteland.MeitouMod;
using Xunit;

public class TextWrapTests
{
    [Fact]
    public void Spaced_text_breaks_between_words()
    {
        Assert.Equal(["The squad", "came home", "at last"], TextWrap.Lines("The squad came home at last", 9, 5));
        Assert.Equal(["The squad ..."], TextWrap.Lines("The squad came home", 9, 1));
        Assert.Equal(["extraordinarily", "so"], TextWrap.Lines("extraordinarily so", 6, 5));
    }

    [Fact]
    public void Text_without_spaces_breaks_inside_and_its_letters_count_double()
    {
        const string text = "ダストキングの一味は、もう二度と戻ってこなかった。";
        var lines = TextWrap.Lines(text, 12, 20);
        Assert.True(lines.Count > 3);
        Assert.Equal(text, string.Concat(lines));
        Assert.All(lines, l => Assert.True(TextWrap.Width(l) <= 14, l));          // a closing mark may hang by one
        Assert.All(lines, l => Assert.DoesNotContain(l[0], "。、"));
    }

    [Fact]
    public void Korean_breaks_at_its_spaces()
    {
        Assert.Equal(["부대가", "돌아왔다"], TextWrap.Lines("부대가 돌아왔다", 9, 5));
        Assert.Equal(6, TextWrap.Width("부대가"));
    }

    [Fact]
    public void A_name_in_japanese_text_stays_whole() =>
        Assert.Contains("Hollin", string.Join("|", TextWrap.Lines("昨日の夜Hollinは腕を失った", 10, 9)));
}

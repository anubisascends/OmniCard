using OmniCard.Imaging;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// The pure parts of the Pokémon code-line reader (<see cref="PokemonCodeReader"/>): the set box read
/// ("SCREN" → SCR + EN, a thin letter lost → two letters), the number read ("017/142", a rarity symbol read as one
/// more digit, a lone energy number), the canonical number form, a part template read backing the Tesseract reads
/// that fit it, and the digit templates reading a line drawn from themselves — touching digits included.
/// </summary>
public class PokemonCodeReaderTests
{
    [Theory]
    [InlineData("SCREN", "SCR", "EN")]
    [InlineData("POR", "POR", null)]
    [InlineData("MEEEN", "MEE", "EN")]
    [InlineData("PORN", "POR", null)]       // the language half read
    [InlineData("jtg en", "JTG", "EN")]
    [InlineData("CR", "CR", null)]          // CRI with its thin "I" lost
    public void ParseSet_ReadsCodeAndLanguage(string text, string set, string? language)
    {
        var parsed = PokemonCodeReader.ParseSet(text);

        Assert.Equal((set, language), parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("4")]
    [InlineData("1AB")]          // a code starts with a letter
    [InlineData("C1")]           // two characters must both be letters
    [InlineData("ABCDEFG")]      // longer than any code + language
    public void ParseSet_RejectsJunk(string text) => Assert.Null(PokemonCodeReader.ParseSet(text));

    [Theory]
    [InlineData("017/142", "17", "142")]
    [InlineData("009/088", "9", "88")]
    [InlineData("072/0884", "72", "88")]     // the rarity dot read as one more digit
    [InlineData("131 / 142", "131", "142")]
    [InlineData("001", "1", null)]           // an energy's lone number
    [InlineData("4 045/088", "45", "88")]    // a read with the total wins over a lone number before it
    public void ParseNumber_ReadsNumberAndTotal(string text, string number, string? total)
    {
        var parsed = PokemonCodeReader.ParseNumber(text);

        Assert.Equal((number, total), parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("000/088")]
    [InlineData("500/088")]   // past any secret rare of an 88-card set
    public void ParseNumber_RejectsJunk(string text) => Assert.Null(PokemonCodeReader.ParseNumber(text));

    [Theory]
    [InlineData("009/088", "9/88")]
    [InlineData("017/142", "17/142")]
    [InlineData("001", "1")]
    [InlineData("000", "0")]
    public void CanonicalNumber_DropsLeadingZeros(string number, string canonical) =>
        Assert.Equal(canonical, PokemonCodeReader.CanonicalNumber(number));

    [Theory]
    [InlineData("78", "88", "?07?/08?", true)]
    [InlineData("76", "88", "?07?/08?", true)]
    [InlineData("17", "86", "011/086", false)]   // a known glyph disagrees
    [InlineData("11", "86", "011/086", true)]
    [InlineData("17", "86", "????", false)]      // nothing known backs anything
    [InlineData("1", null, "001", true)]
    public void FitsGlyphs_LinesTheReadUpWithTheKnownGlyphs(string number, string? total, string glyphs, bool fits) =>
        Assert.Equal(fits, PokemonCodeReader.FitsGlyphs(number, total, glyphs));

    [Theory]
    [InlineData("017/142", 3)]
    [InlineData("051/088", 3)]
    [InlineData("131/142", 3)]
    [InlineData("001", 3)]
    public void ReadGlyphs_ReadsALineDrawnFromTheTemplates(string text, int gap)
    {
        var (ink, width, height) = Line(text, gap);

        Assert.Equal(text, PokemonCodeReader.ReadGlyphs(ink, width, height));
    }

    [Fact]
    public void SegmentGlyphs_CutsTouchingDigits()
    {
        // "88" with the strokes touching: one run of ink, two digits.
        var (ink, width, height) = Line("88", gap: -1);

        Assert.Equal(2, PokemonCodeReader.SegmentGlyphs(ink, width, height).Count);
        Assert.Equal("88", PokemonCodeReader.ReadGlyphs(ink, width, height));
    }

    [Fact]
    public void ReadGlyphs_SpeckOrSymbolIsUnknown()
    {
        // A solid block is no digit.
        const int w = 20, h = 24;
        var ink = Enumerable.Repeat(true, w * h).ToArray();

        Assert.Equal("?", PokemonCodeReader.ReadGlyphs(ink, w, h));
    }

    /// <summary>The templates of <paramref name="text"/> side by side at twice their size, each trimmed to its ink
    /// columns, <paramref name="gap"/> columns apart (negative: overlapping).</summary>
    private static (bool[] Ink, int Width, int Height) Line(string text, int gap)
    {
        const int scale = 2;
        int gw = PokemonCodeReader.GlyphWidth, gh = PokemonCodeReader.GlyphHeight;
        var glyphs = text.Select(c =>
        {
            var t = PokemonCodeReader.Templates[c];
            var cols = Enumerable.Range(0, gw).Where(x => Enumerable.Range(0, gh).Any(y => t[y * gw + x])).ToList();
            return (Template: t, X0: cols.Min(), X1: cols.Max());
        }).ToList();
        int width = glyphs.Sum(g => (g.X1 - g.X0 + 1) * scale) + Math.Max(0, gap) * (glyphs.Count + 1) + 4;
        int height = gh * scale + 4;
        var ink = new bool[width * height];
        int left = Math.Max(0, gap) + 2;
        foreach (var (template, x0, x1) in glyphs)
        {
            for (int y = 0; y < gh * scale; y++)
                for (int x = 0; x < (x1 - x0 + 1) * scale; x++)
                    if (template[y / scale * gw + x0 + x / scale]) ink[(y + 2) * width + left + x] = true;
            left += (x1 - x0 + 1) * scale + gap;
        }
        return (ink, width, height);
    }
}

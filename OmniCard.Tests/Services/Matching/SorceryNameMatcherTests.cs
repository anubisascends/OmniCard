using OmniCard.CardMatching.Games;
using OmniCard.Imaging;

namespace OmniCard.Tests.Services.Matching;

/// <summary>Sorcery: Contested Realm name reads against catalog names: product tags stripped, letters only, the
/// name found near the start of the read (a Site's read carries its type line), a few misread letters tolerated,
/// short names exact. The reads are real Tesseract output on TCGplayer's catalog images.</summary>
public class SorceryNameMatcherTests
{
    [Theory]
    [InlineData("Scorched Earth", "Scorched Earth")]
    [InlineData("Scorched Earth (Foil)", "Scorched Earth")]
    [InlineData("Foot Soldier (1) (Box Topper)", "Foot Soldier")]
    [InlineData("Blink (Foil) (Misprint)", "Blink")]
    [InlineData("Autumn Unicorn (Preconstructed Deck)", "Autumn Unicorn")]
    [InlineData("Burned/Engulfed (Box Topper)", "Burned/Engulfed")]
    [InlineData("(Odd) Name", "(Odd) Name")]
    public void PrintedName_DropsTrailingTags(string product, string expected) =>
        Assert.Equal(expected, SorceryNameMatcher.PrintedName(product));

    [Theory]
    [InlineData("All-terrain Vestments", "allterrainvestments")]
    [InlineData("Dragonlord's Lair", "dragonlordslair")]
    [InlineData("Séverine", "severine")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Normalize_LettersAndDigitsOnly(string? text, string expected) =>
        Assert.Equal(expected, SorceryNameMatcher.Normalize(text));

    [Theory]
    // Exact, with frame marks before the name and stray text after it.
    [InlineData("Silence", "Silence", 1.0)]
    [InlineData("Scavenging Fiend", "_ Scavenging Fiend", 1.0)]
    [InlineData("Critical Strike", ". Critical Strike", 1.0)]
    [InlineData("Persecutor", "| _Persecutor :", 1.0)]
    // A Site's read: the name, then its type line.
    [InlineData("Simple Village", "; Simple Village - An Ordinary Site of fecundity", 1.0)]
    [InlineData("Battlefield", "Battlefield - an Elite Site of the wages of war", 1.0)]
    // Misread letters in the decorative typeface.
    [InlineData("Amulet of Niniane", "— Amalet of Niniane", 0.93)]
    [InlineData("Guile Sirens", "Gaile Sirens", 0.9)]
    [InlineData("Rhongomyniad", "Khongomyniad", 0.9)]
    [InlineData("Kingdom of Agartha", "Kingdom of Aqartha -& Unique Site at creation’s core", 0.93)]
    [InlineData("Accursed Desert", "~ Accarsed Desert - an Ordinary Site seared by sun and sin", 0.92)]
    // fi-8170 scans: "u" read as "a" counts as exact, even in a short name.
    [InlineData("Duel", "3 ha Dael", 1.0)]
    [InlineData("Harassing Ruffians", "y= Harassing Raffians", 1.0)]
    [InlineData("Lumbering Giant", "*  Lambering Giant", 1.0)]
    [InlineData("Thieving Magpie", "VY = Thieving htacrpie", 0.7)]
    [InlineData("Treetop Hideout", "a Treetop Hideout - An Ordinary Site to stay unseen 2", 1.0)]
    public void Similarity_NamesTheCard(string name, string read, double atLeast)
    {
        var sim = SorceryNameMatcher.Similarity(SorceryNameMatcher.Normalize(name), SorceryNameMatcher.Normalize(read));
        Assert.True(sim >= atLeast, $"{name} vs {read}: {sim}");
    }

    [Theory]
    // Another card altogether.
    [InlineData("Arid Desert", "Scorched Earth")]
    [InlineData("Silence", "ee ws ae on 6 bel")]
    // The name must be near the start: not found deep inside a Site's type line.
    [InlineData("Ruin", "Arid Desert - An Ordinary Site of ruin")]
    // A short name read one letter off is another word.
    [InlineData("Duel", "Dual")]
    public void Similarity_DoesNotName(string name, string read) =>
        Assert.Equal(0, SorceryNameMatcher.Similarity(SorceryNameMatcher.Normalize(name), SorceryNameMatcher.Normalize(read)));

    [Fact]
    public void PrefixDistance_SkipsAFewLeadingCharacters_IgnoresTheTail()
    {
        Assert.Equal(0, SorceryNameMatcher.PrefixDistance("druid", "xxdruidtopper"));
        Assert.Equal(1, SorceryNameMatcher.PrefixDistance("druid", "xxdraidtopper"));
        // Four leading characters: one more than the free slack.
        Assert.Equal(1, SorceryNameMatcher.PrefixDistance("druid", "xxxxdruid"));
    }

    [Theory]
    [InlineData(716, 1000, 0)]
    [InlineData(1000, 716, 90)]
    [InlineData(500, 500, 0)]
    public void ToPortrait_TurnsLandscapeAQuarterClockwise(int width, int height, int expected) =>
        Assert.Equal(expected, SorceryNameReader.ToPortrait(width, height));

    [Theory]
    [InlineData("  ‘Sorcerer,\n", "‘Sorcerer,")]
    [InlineData("Wall of\nFire", "Wall of Fire")]
    [InlineData("a |", null)]
    [InlineData("", null)]
    public void Clean_KeepsReadsWithLetters(string text, string? expected) =>
        Assert.Equal(expected, SorceryNameReader.Clean(text));
}

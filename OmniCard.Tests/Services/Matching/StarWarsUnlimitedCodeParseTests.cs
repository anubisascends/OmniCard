using OmniCard.Imaging;

namespace OmniCard.Tests.Services.Matching;

/// <summary>Parsing Star Wars: Unlimited code-line reads (raw Tesseract output from the sample scans): the rarity
/// icon between the language and the number reads as junk letters, the bullet as '-', '*' or nothing; digits
/// misread as letters; tokens' "T3/T4"; and the canonical number both sides are compared in.</summary>
public class StarWarsUnlimitedCodeParseTests
{
    [Theory]
    [InlineData("TS26-EN G T3/TA", "TS26", "EN")]
    [InlineData("TWI-EN MB 086/257", "TWI", "EN")]
    [InlineData("SEC*EN G 25/264", "SEC", "EN")]
    [InlineData("SOREN 092/252", "SOR", "EN")]
    [InlineData("JTL*EN", "JTL", "EN")]
    [InlineData("SOR • FR", "SOR", "FR")]
    public void ParseSet(string text, string set, string language) =>
        Assert.Equal((set, language), StarWarsUnlimitedCodeReader.ParseSet(text));

    [Theory]
    [InlineData("")]
    [InlineData("© LFL © FFG")]
    [InlineData("1828-EN")]      // a code starting with a digit is a misread
    public void ParseSet_Nothing(string text) => Assert.Null(StarWarsUnlimitedCodeReader.ParseSet(text));

    [Theory]
    [InlineData("TS26-EN G 76/84", "76", "84")]
    [InlineData("TWI-EN MB 086/257", "86", "257")]
    [InlineData("SOR-EN MB 071/252", "71", "252")]
    [InlineData("O7/252", "7", "252")]
    [InlineData("SOREN 3 092/252", "92", "252")]
    [InlineData("TS26-EN G T3/T4", "T3", "T4")]
    [InlineData("16/84", "16", "84")]
    public void ParseNumber(string text, string number, string total) =>
        Assert.Equal((number, total), StarWarsUnlimitedCodeReader.ParseNumber(text));

    [Theory]
    [InlineData("T3184")]       // the slash lost
    [InlineData("TS26-EN G TVTA")]
    [InlineData("TT4")]
    [InlineData("T3/84")]       // a token number with a card total
    public void ParseNumber_Nothing(string text) => Assert.Null(StarWarsUnlimitedCodeReader.ParseNumber(text));

    // Foils of the sets TCGplayer sells them apart in print their own number alone ("SEC • EN [rarity] 721").
    [Theory]
    [InlineData("721", "721")]
    [InlineData(" 0723 ", "723")]
    [InlineData("1034", "1034")]
    [InlineData("72I", "721")]
    public void ParseBareNumber(string text, string number) =>
        Assert.Equal((number, (string?)null), StarWarsUnlimitedCodeReader.ParseBareNumber(text));

    [Theory]
    [InlineData("")]
    [InlineData("211/264")]     // a total: ParseNumber's
    [InlineData("211264")]      // the slash lost: not a bare number
    [InlineData("211 264")]
    [InlineData("T3")]
    [InlineData("I21")]         // must start with a digit
    [InlineData("72")]          // part of "721": variants number past the set's cards
    [InlineData("7")]
    public void ParseBareNumber_Nothing(string text) => Assert.Null(StarWarsUnlimitedCodeReader.ParseBareNumber(text));

    // Raw whole-line reads of the user's SEC/JTL foil scans.
    [Theory]
    [InlineData("SEC-EN 721", "721")]
    [InlineData("SEC-ENG - 781", "781")]
    [InlineData("SEC-EN GG 706", "706")]
    [InlineData("SEC*EN  607", "607")]
    [InlineData("ICZT-EN 434", "434")]
    [InlineData("SEC-EN 849 S", "849")]       // junk after the number
    [InlineData("HMW-EN 701 8", "701")]
    [InlineData("SEC-ENG 916 *", "916")]
    [InlineData("SEC-EN 2 836 X", "836")]
    [InlineData("SEC-EN G 958.", "958")]
    public void ParseLineBareNumber(string text, string number) =>
        Assert.Equal((number, (string?)null), StarWarsUnlimitedCodeReader.ParseLineBareNumber(text));

    [Theory]
    [InlineData("SEC-EN 02")]          // part of a number
    [InlineData("SEC-EN 211 264")]     // the slash lost
    [InlineData("SEC-EN 21 264")]
    [InlineData("SEC-EN 264 21")]
    [InlineData("SEC EN")]
    [InlineData("721")]                // no set + language before it
    [InlineData("- F- - 2 -")]
    public void ParseLineBareNumber_Nothing(string text) => Assert.Null(StarWarsUnlimitedCodeReader.ParseLineBareNumber(text));

    [Theory]
    [InlineData("033/262", "33/262")]
    [InlineData("33/262", "33/262")]
    [InlineData("285", "285")]
    [InlineData("T01", "T1")]
    [InlineData("030/262 // T04/T04", "30/262")]
    [InlineData("20/264  // T01/T02", "20/264")]
    public void CanonicalNumber(string number, string canonical) =>
        Assert.Equal(canonical, StarWarsUnlimitedCodeReader.CanonicalNumber(number));
}

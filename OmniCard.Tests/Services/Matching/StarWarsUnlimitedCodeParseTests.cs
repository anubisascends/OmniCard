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

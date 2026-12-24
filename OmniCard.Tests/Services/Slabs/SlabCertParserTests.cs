using OmniCard.Collection.Slabs;
using OmniCard.Shared.Slabs;

namespace OmniCard.Tests.Services.Slabs;

public class SlabCertParserTests
{
    [Theory]
    [InlineData("12345678")]
    [InlineData("  12345678\r\n")]
    [InlineData("0012345678")]                                    // the 1D barcode pads it
    [InlineData("]C012345678")]                                   // the scanner names the symbology first
    [InlineData("1234 5678")]
    [InlineData("1234-5678")]
    [InlineData("PSA 12345678")]
    [InlineData("Cert #12345678")]
    [InlineData("https://www.psacard.com/cert/12345678")]         // the QR code
    [InlineData("https://www.psacard.com/cert/12345678/psa")]
    [InlineData("]Q1http://psacard.com/CERT/12345678?utm=label")]
    [InlineData("www.psacard.com/cert/0012345678")]
    public void Psa_ReadsTheNumber(string code) => Assert.Equal("12345678", SlabCertParser.Parse(GradingCompany.Psa, code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1234")]                                          // too short
    [InlineData("12345678901")]                                   // too long
    [InlineData("00000000")]
    [InlineData("12A45678")]
    [InlineData("https://www.psacard.com/pop/tcg-cards/12345678")] // a link to something else
    [InlineData("https://omnicard.example/card/12345678")]
    [InlineData("https://www.psacard.com/cert/abcdef")]
    public void Psa_RefusesAnythingElse(string? code) => Assert.Null(SlabCertParser.Parse(GradingCompany.Psa, code));

    [Theory]
    [InlineData("0001234567", "0001234567")]                      // theirs may start with zeros
    [InlineData("a1234567", "A1234567")]
    [InlineData("1234-567", "1234-567")]
    [InlineData("#123 456", "123456")]
    [InlineData("ABC", null)]
    [InlineData("12/34", null)]
    public void OtherCompanies_AreKeptAsPrinted(string code, string? expected) =>
        Assert.Equal(expected, SlabCertParser.Parse(GradingCompany.Cgc, code));
}

public class SlabInfoTests
{
    [Theory]
    [InlineData("10", 10d)]
    [InlineData("GEM MT 10", 10d)]
    [InlineData("MINT+ 9.5", 9.5d)]
    [InlineData("Authentic", null)]
    [InlineData("1999", null)]
    [InlineData(null, null)]
    public void GradeValue_IsTheNumberInTheGrade(string? grade, double? expected) =>
        Assert.Equal(expected, SlabExtensions.ParseGradeValue(grade));

    [Fact]
    public void Label_NamesTheCompanyGradeAndCertificate()
    {
        Assert.Equal("PSA 10 #12345678", new SlabInfo { GradingCompany = GradingCompany.Psa, Grade = "10", CertNumber = "12345678" }.SlabLabel());
        Assert.Equal("BGS 9.5", new SlabInfo { GradingCompany = GradingCompany.Bgs, Grade = "9.5" }.SlabLabel());
        Assert.Null(new SlabInfo().SlabLabel());
    }

    [Fact]
    public void Json_RoundTrips_AndSurvivesBadText()
    {
        var slab = new SlabInfo { GradingCompany = GradingCompany.Bgs, Grade = "9.5", GradeValue = 9.5, CertNumber = "A1", MetadataJson = "{}" };
        var back = SlabInfo.FromJson(slab.ToJson())!;
        Assert.Equal((GradingCompany.Bgs, "9.5", 9.5, "A1", "{}"), (back.GradingCompany, back.Grade, back.GradeValue, back.CertNumber, back.MetadataJson));
        Assert.Null(SlabInfo.FromJson("not json"));
        Assert.Null(SlabInfo.FromJson(null));
    }

    [Theory]
    [InlineData("beckett", GradingCompany.Bgs)]
    [InlineData(" psa ", GradingCompany.Psa)]
    [InlineData("0", null)]
    [InlineData("nobody", null)]
    public void Company_IsReadFromItsLabel(string text, GradingCompany? expected) => Assert.Equal(expected, GradingCompanies.Parse(text));

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Active", false)]
    [InlineData("Valid", false)]
    [InlineData("Inactive", true)]
    [InlineData("Deactivated", true)]
    [InlineData("Reported stolen", true)]
    public void AStatusOtherThanInGoodStanding_IsAWarning(string? status, bool warns) =>
        Assert.Equal(warns, new SlabVerificationResult { ItemStatus = status }.HasStatusWarning);
}

using OmniCard.Imaging;

namespace OmniCard.Tests.Services.Matching;

/// <summary>Parsing OCR reads of a Disney Lorcana collector line ("54/204 • EN • 1") into number,
/// language and set — including the bullets read as '-', '.' or nothing, and 'I'/'O' for '1'/'0'.</summary>
public class LorcanaCodeParseTests
{
    [Theory]
    [InlineData("54/204 • EN • 1", "54/204", "EN", "1")]
    [InlineData("15/204 - EN - 1", "15/204", "EN", "1")]
    [InlineData("15/204-EN-1", "15/204", "EN", "1")]
    [InlineData("32/204  EN-1", "32/204", "EN", "1")]
    [InlineData("14/204 EN1", "14/204", "EN", "1")]
    [InlineData("160/204 - EN - 1", "160/204", "EN", "1")]
    [InlineData("64/204 EN-1 T", "64/204", "EN", "1")]
    [InlineData("I3/2O4 · FR · I2", "13/204", "FR", "12")]
    [InlineData("4a/204 • DE • 8", "4a/204", "DE", "8")]
    [InlineData("223/204 • EN • Q1", "223/204", "EN", "Q1")]
    public void Parses(string read, string number, string language, string set)
    {
        var code = LorcanaCodeReader.Parse(read);

        Assert.NotNull(code);
        Assert.Equal(number, code.Number);
        Assert.Equal(language, code.Language);
        Assert.Equal(set, code.SetCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("AUNOA ENT")]
    [InlineData("1204-EN-1")]      // the slash was lost: the number can't be split from the total
    [InlineData("54/204 XX 1")]    // not a language marker
    [InlineData("Giulia Riva")]
    public void RejectsOtherText(string read) => Assert.Null(LorcanaCodeReader.Parse(read));
}

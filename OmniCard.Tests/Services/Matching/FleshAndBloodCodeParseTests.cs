using OmniCard.Imaging;

namespace OmniCard.Tests.Services.Matching;

/// <summary>Parsing OCR reads of a Flesh and Blood card's bottom line ("CRU038 bimawithpencil © 2021 …",
/// "EN | PEN210 Mariusz Gandzel … © 2025 …") into the numbers it could be and the language. The reads are real
/// Tesseract output from fi-8170 scans: digits read as look-alike letters, the rarity icon glued to the front, a
/// number split in two.</summary>
public class FleshAndBloodCodeParseTests
{
    [Theory]
    [InlineData("C CRU038 bimawithpencil 2021 Legend Story Studios", "CRU038")]
    [InlineData("EN | PEN210 Mariusz Gandzel 2025 Le", "PEN210")]
    [InlineData("a  UPROIS Hoang Lap 2022 Legend Story Studios NZ", "UPR015")]   // O, I, S for 0, 1, 5
    [InlineData("EN | PENOOS Surya Prasetya 2025 Leger", "PEN005")]              // no real digit, all capitals
    [InlineData("ee SS -WTROG7 Yulia Litvinova 2020 Legend StoryStudios", "WTR067")]
    [InlineData("EN | tAR100 Tatiana Krstic 2026 L", "TAR100")]                   // lower case: the service maps T → I
    [InlineData("1HP123 Someone 2021 Legend Story Studios", "1HP123")]
    public void FirstNumber(string read, string number) =>
        Assert.Equal(number, FleshAndBloodCodeReader.Numbers(read)[0]);

    [Theory]
    [InlineData("Tay R CCRU038 Narendra B Adi 2021", "CRU038")]                  // the icon read as a letter in front
    [InlineData("er ee Ss - WT R066 Yulia Litvinova 2020 Legend", "WTR066")]      // a number read in two pieces
    public void AmongTheNumbers(string read, string number) =>
        Assert.Contains(number, FleshAndBloodCodeReader.Numbers(read));

    [Theory]
    [InlineData("")]
    [InlineData("Legend Story Studios")]
    [InlineData("Yulia Litvinova 2020 Legend Story Studios")]   // the year has no set prefix
    [InlineData("Mateusz Wisniewski Lobs")]                     // lower-case look-alikes without a digit aren't a number
    public void NoNumber(string read) => Assert.Empty(FleshAndBloodCodeReader.Numbers(read));

    [Theory]
    [InlineData("EN | PEN210 Mariusz Gandzel", "EN")]
    [InlineData("EN I PENOO9 Surya Prasetya", "EN")]
    [InlineData("DE | PEN210 Mariusz Gandzel", "DE")]
    [InlineData("C CRU038 bimawithpencil 2021", null)]          // older frames print no language
    public void Language(string read, string? language) =>
        Assert.Equal(language, FleshAndBloodCodeReader.Language(read));
}

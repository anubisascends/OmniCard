using OmniCard.Imaging;

namespace OmniCard.Tests.Services.Games;

public class RiftboundOcrParseTests
{
    [Theory]
    [InlineData("UNL • 150/219", "UNL-150")]
    [InlineData("UNL 150/219", "UNL-150")]     // bullet dropped by OCR
    [InlineData("OGN · 209/298", "OGN-209")]   // middle-dot separator
    [InlineData("SFD•96/221", "SFD-96")]        // no spaces
    [InlineData("UNL • 208/219", "UNL-208")]    // Battlefield card (landscape), 3-digit collector
    [InlineData("UNL·166/219", "UNL-166")]      // portrait card, middle-dot, no spaces
    public void ExtractsSetAndCollector_IgnoringTotal(string ocr, string expected)
    {
        Assert.True(OcrMatchingService.TryExtractRiftboundNumber(ocr, out var formatted));
        Assert.Equal(expected, formatted);
    }

    [Theory]
    [InlineData("UNL • T03", "UNL-T03")]        // token battlefield: no total
    [InlineData("UNL · T01", "UNL-T01")]
    [InlineData("UNL T1", "UNL-T01")]
    [InlineData("UNL • TO3", "UNL-T03")]        // a 0 read as O
    public void ExtractsTokenNumber(string ocr, string expected)
    {
        Assert.True(OcrMatchingService.TryExtractRiftboundNumber(ocr, out var formatted));
        Assert.Equal(expected, formatted);
    }

    [Theory]
    [InlineData("League Splash Team")]  // flavour/credit line, no number pattern
    [InlineData("")]
    [InlineData("ET - T00")]            // noise read off a card held upside down
    [InlineData("EDS T00")]
    public void RejectsNonCollectorText(string ocr)
    {
        Assert.False(OcrMatchingService.TryExtractRiftboundNumber(ocr, out _));
    }
}

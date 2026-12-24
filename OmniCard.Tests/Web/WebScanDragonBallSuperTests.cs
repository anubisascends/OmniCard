using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.CardMatching.Games;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Tests.Services.Matching;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>A Dragon Ball Super CCG scan is read whichever way the card went through the scanner (a Z-Extra is printed
/// sideways, so it always scans on its side), and the number is looked up with the turned image's hash.</summary>
public class WebScanDragonBallSuperTests
{
    [Theory]
    [InlineData("BT22-060-scan-sideways", 90, "BT22-060")]
    [InlineData("BT22-060-scan-sideways", 270, "BT22-060")]
    [InlineData("BT20-102-scan-yellow", 0, "BT20-102")]
    [InlineData("BT20-102-scan-yellow", 180, "BT20-102")]
    public async Task TheNumberIsRead_WhicheverWayTheCardLies(string fixture, int turnedBy, string number)
    {
        using var card = DragonBallSuperNumberOcrTests.CardFromFixture(fixture);
        using var fed = ImageOps.Rotate(card, turnedBy);
        var hasher = new PerceptualHashService(NullLogger<PerceptualHashService>.Instance);
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);

        (ulong Hash, OcrMatchResult Ocr)? asked = null;
        var game = new Mock<ICardGameService>();
        game.Setup(g => g.Game).Returns(CardGame.DragonBallSuper);
        game.Setup(g => g.FindClosestMatch(It.IsAny<ulong>(), It.IsAny<ulong[]?>(), It.IsAny<OcrMatchResult?>(),
                It.IsAny<IReadOnlySet<string>?>(), It.IsAny<IReadOnlySet<string>?>(), It.IsAny<int>(), It.IsAny<ulong?>()))
            .Returns((ulong hash, ulong[]? _, OcrMatchResult? read, IReadOnlySet<string>? _, IReadOnlySet<string>? _, int _, ulong? _) =>
            {
                game.Setup(g => g.LastMatchDiagnostics).Returns(new MatchDiagnostics { DecisionPhase = read is null ? "NoMatch" : "OcrCollectorNumber" });
                if (read is null) return null;
                asked = (hash, read);
                return new CardMatch { Name = "Read", GameSpecificId = "1", CollectorNumber = read.CollectorNumber!, Confidence = 100 };
            });

        var dto = await new WebScanMatchingService(hasher, ocr, [game.Object], NullLogger<WebScanMatchingService>.Instance)
            .MatchAsync(ImageOps.EncodePng(fed), CardGame.DragonBallSuper, isFoil: false);

        Assert.Equal(number, dto.CollectorNumber);
        Assert.NotNull(asked);
        Assert.True(asked.Value.Ocr.CollectorNumberConfidence >= DragonBallSuperService.SureReadConfidence);
        if (turnedBy != 0) Assert.Equal(hasher.ComputeHash(card), asked.Value.Hash);
    }
}

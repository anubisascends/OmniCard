using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Services.Grading;
using OmniCard.Tests.Services.Matching;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Grading;
using SkiaSharp;

namespace OmniCard.Tests.Web.Grading;

/// <summary>The web side of grading: the game's card back is recognised from the app's own back image, and the
/// scanner the image came from decides what the grader is told (camera, a scanner that crops into the card).</summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class ConditionGradingServiceTests
{
    private static string WebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OmniCard.Web"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "OmniCard.Web", "wwwroot");
    }

    internal static ConditionGradingService Create(ScannerCalibrationProfile? profile = null)
    {
        var normalizer = new Mock<IScanNormalizer>();
        normalizer.Setup(n => n.Normalize(It.IsAny<byte[]>(), It.IsAny<CardGame>(), It.IsAny<string?>(), It.IsAny<int?>()))
            .Returns((byte[] image, CardGame _, string? _, int? _) =>
                new ScannerReading(new NormalizedScan(image, false, "test"), profile ?? ScannerCalibrationProfiles.Fi8170));
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.WebRootPath).Returns(WebRoot());
        var dataPath = new Mock<IDataPathService>();
        dataPath.SetupGet(d => d.DataDirectory).Returns(Path.Combine(Path.GetTempPath(), "omnicard-grading-tests"));
        var images = new CardImageCacheService(dataPath.Object, new Mock<IHttpClientFactory>().Object,
            NullLogger<CardImageCacheService>.Instance);
        return new ConditionGradingService(normalizer.Object, new Mock<ICardService>().Object, images, env.Object,
            NullLogger<ConditionGradingService>.Instance);
    }

    private static byte[] Plain(byte grey)
    {
        using var bitmap = new SKBitmap(800, 1100);
        bitmap.Erase(new SKColor(grey, (byte)(grey / 2), 40));
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void IsCardBack_RecognisesTheGamesBack_AndNothingElse()
    {
        var service = Create();
        var back = SyntheticScans.Scan(); // a scan of the clean MTG back

        Assert.True(service.IsCardBack(back, CardGame.Mtg));
        Assert.False(service.IsCardBack(Plain(200), CardGame.Mtg));
        Assert.False(service.IsCardBack([1, 2, 3], CardGame.Mtg)); // unreadable: matched as before
    }

    [Fact]
    public async Task Grade_ATidyScan_ComesBackWithACondition()
    {
        var scan = SyntheticScans.Scan();
        var estimate = await Create().GradeAsync(scan, scan, CardGame.Mtg, null, false, null, null);

        Assert.Equal("NM", estimate.Condition);
        Assert.True(estimate.HasBack);
        Assert.DoesNotContain("NoBack", estimate.Limitations);
        Assert.Equal(4, estimate.Axes.Count);
    }

    [Fact]
    public async Task Grade_TellsTheGraderWhereTheImageCameFrom()
    {
        var scan = SyntheticScans.Scan();

        var camera = await Create().GradeAsync(scan, null, CardGame.Mtg, null, false,
            ScannerCalibrationProfiles.ReferenceId, null);
        Assert.Contains("Camera", camera.Limitations);
        Assert.Equal("Low", camera.ConfidenceLevel);

        var cropped = await Create(ScannerCalibrationProfiles.Rs40).GradeAsync(scan, null, CardGame.Mtg, null, false,
            null, null);
        Assert.Contains("CroppedEdges", cropped.Limitations);
    }
}

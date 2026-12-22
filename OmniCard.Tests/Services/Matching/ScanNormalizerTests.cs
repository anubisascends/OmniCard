using OmniCard.Imaging;
using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Tests.Fakes;
using SkiaSharp;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// The scan normalizer on the paired Ricoh fi-8170 / Canon RS40 samples (TestData/ScannerMargins, the same
/// file number is the same card): geometry, pass-through rules and the built-in profiles. The OCR proof of
/// the RS40 profile is <see cref="ScannerProfileVerificationTests"/>.
/// </summary>
public class ScanNormalizerTests
{
    private static byte[] Ricoh(string n) => File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "Ricoh", n + ".png"));
    private static byte[] Rs40(string n) => File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "RS40", n + ".png"));
    private static ScannerCalibration Rs40Calibration => ScannerCalibrationProfiles.Rs40.Calibration;

    [Fact]
    public void Reference_PassesThroughByteForByte()
    {
        var image = Ricoh("0001");
        var result = ScanNormalizer.Normalize(image, CardGame.Lorcana, ScannerCalibration.Reference);
        Assert.False(result.Applied);
        Assert.Same(image, result.Image);
    }

    /// <summary>The reference scan with <paramref name="left"/> columns of PaperStream's flat white fill added on the
    /// left (and <paramref name="right"/> on the right), as it pads white-bordered cards.</summary>
    private static byte[] Padded(byte[] image, int left, int right = 0)
    {
        using var src = ImageOps.Decode(image);
        using var padded = ImageOps.Create(src.Width + left + right, src.Height, new SKColor(240, 240, 240));
        ImageOps.DrawOver(padded, src, left, 0);
        return ImageOps.EncodePng(padded);
    }

    [Theory]
    [InlineData(60, 0)]
    [InlineData(31, 0)]
    [InlineData(0, 45)]
    public void PaddedReferenceScan_IsCutBackToTheLayout(int left, int right)
    {
        var original = Ricoh("0001");
        var result = ScanNormalizer.Normalize(Padded(original, left, right), CardGame.Lorcana, ScannerCalibration.Reference);
        Assert.True(result.Applied, result.Reason);

        using var bmp = ImageOps.Decode(result.Image);
        var layout = ScanLayout.For(CardGame.Lorcana);
        Assert.Equal((layout.Width, layout.Height), (bmp.Width, bmp.Height));

        // What the matcher sees is the scan as the reference scanner frames it: the same pHash, give or take.
        var hasher = new PerceptualHashService(Microsoft.Extensions.Logging.Abstractions.NullLogger<PerceptualHashService>.Instance);
        using var originalBmp = ImageOps.Decode(original);
        Assert.InRange(PerceptualHashService.HammingDistance(hasher.ComputeHash(originalBmp), hasher.ComputeHash(bmp)), 0, 4);
    }

    [Fact]
    public void FlatFillOnlyAlongTheBottom_IsTheLayoutsOwnMargin()
    {
        // Every fi-8170 scan carries 10-14 rows of flat fill below the card: that is the layout, not padding.
        var image = Ricoh("0001");
        using var bmp = ImageOps.Decode(image);
        var fill = ScanFill.Find(ImageOps.GetBgra(bmp), bmp.Width, bmp.Height);
        Assert.Equal((0, 0, 0), (fill.Left, fill.Top, fill.Right));
        Assert.InRange(fill.Bottom, ScanFill.MinFillPx, 20);
        Assert.Null(ScanNormalizer.Reframe(image, CardGame.Lorcana));
    }

    /// <summary>A capture as the SPA's camera scanner cuts it (ClientApp/src/utils/cardDetect.ts ▸ scanLayoutFor):
    /// the card body deskewed onto exactly the reference layout, flat bed down both sides. That flat bed is what
    /// <see cref="ScanFill"/> takes for scanner padding, so this pins that a capture is never cut down again,
    /// even read under a reference-layout profile instead of the <c>reference</c> pass-through.</summary>
    [Theory]
    [InlineData(CardGame.Mtg)]
    [InlineData(CardGame.Gundam)]
    [InlineData(CardGame.YuGiOh)]
    public void SpaCameraCapture_IsNeverCroppedAgain(CardGame game)
    {
        var layout = ScanLayout.For(game);
        using var capture = ImageOps.Create(layout.Width, layout.Height,
            new SKColor(ScanLayout.BedGrey, ScanLayout.BedGrey, ScanLayout.BedGrey));
        // A white-bordered card (the risky kind: its border is flat too) with some art inside.
        using var card = ImageOps.Create(layout.CardWidthPx, layout.CardHeightPx, new SKColor(250, 250, 250));
        using var art = ImageOps.Create(layout.CardWidthPx - 80, layout.CardHeightPx / 2, new SKColor(60, 90, 140));
        ImageOps.DrawOver(card, art, 40, 60);
        ImageOps.DrawOver(capture, card, ScanLayout.PadLeft, ScanLayout.PadTop);
        var image = ImageOps.EncodePng(capture);

        Assert.Null(ScanNormalizer.Reframe(image, game));
        var result = ScanNormalizer.Normalize(image, game, ScannerCalibration.Reference);
        Assert.False(result.Applied, result.Reason);
        Assert.Same(image, result.Image);
    }

    /// <summary>Webcam / phone captures pass through untouched, so the SPA must cut them into this exact layout:
    /// its constants (ClientApp/src/utils/cardDetect.ts) are read back here and must match.</summary>
    [Fact]
    public void SpaCaptureLayout_MatchesTheReferenceLayout()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "OmniCard.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "OmniCard.Web", "ClientApp", "src", "utils", "cardDetect.ts"));

        double Ratio(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(source, $@"const {name} = (\d+) / (\d+);");
            Assert.True(m.Success, name);
            return double.Parse(m.Groups[1].Value) / double.Parse(m.Groups[2].Value);
        }
        int Field(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(source, $@"\b{name}: (\d+),");
            Assert.True(m.Success, name);
            return int.Parse(m.Groups[1].Value);
        }

        Assert.Equal(ScanLayout.PxPerMmX, Ratio("PX_PER_MM_X"), 9);
        Assert.Equal(ScanLayout.PxPerMmY, Ratio("PX_PER_MM_Y"), 9);
        Assert.Equal(ScanLayout.PadLeft, Field("padL"));
        Assert.Equal(ScanLayout.PadTop, Field("padT"));
        Assert.Equal(ScanLayout.PadRight, Field("padR"));
        Assert.Equal(ScanLayout.PadBottom, Field("padB"));
        Assert.Equal(ScanLayout.BedGrey, Field("bed"));
    }

    [Fact]
    public void BlankPage_IsNotAPaddedCard()
    {
        var page = TestImages.Png(637, 825, new SKColor(240, 240, 240));
        Assert.Null(ScanNormalizer.Reframe(page, CardGame.Mtg));
        Assert.Null(ScanNormalizer.Reframe(TestImages.Png(1061, 769, SKColors.White), CardGame.Mtg)); // landscape
    }

    [Theory]
    [InlineData(CardGame.Lorcana)]
    [InlineData(CardGame.Mtg)]
    public void Rs40Scan_ComesOutInTheReferenceLayout(CardGame game)
    {
        var result = ScanNormalizer.Normalize(Rs40("0001"), game, Rs40Calibration);
        Assert.True(result.Applied, result.Reason);
        Assert.Equal(300, result.DpiX!.Value, 1);

        using var bmp = ImageOps.Decode(result.Image);
        var layout = ScanLayout.For(game);
        Assert.Equal((769, 1061), (layout.Width, layout.Height));
        Assert.Equal((layout.Width, layout.Height), (bmp.Width, bmp.Height));

        // The bed strips stay bed grey; the card body (including the edge the RS40 cut off) is card.
        var px = ImageOps.GetBgra(bmp);
        Assert.Equal(ScanLayout.BedGrey, px[(500 * bmp.Width + 3) * 4]);                 // left bed
        Assert.Equal(ScanLayout.BedGrey, px[((bmp.Height - 3) * bmp.Width + 400) * 4]);    // bottom bed
        Assert.True(px[(500 * bmp.Width + ScanLayout.PadLeft + 2) * 4] < 120,              // Lorcana's black border
            "the cut-off card edge is filled from the card's own border");
    }

    [Fact]
    public void YugiohCards_UseTheirSmallerCard()
    {
        var layout = ScanLayout.For(CardGame.YuGiOh);
        Assert.Equal(59, layout.CardWidthMm);
        Assert.True(layout.Width < ScanLayout.For(CardGame.Mtg).Width);
    }

    [Fact]
    public void ReferenceScanUnderTheRs40Profile_IsLeftAlone()
    {
        // A Ricoh scan (or a webcam capture) sent under the wrong profile: framed with a margin, so it
        // covers more of the card than an RS40 scan ever does.
        var image = Ricoh("0001");
        var result = ScanNormalizer.Normalize(image, CardGame.Lorcana, Rs40Calibration);
        Assert.False(result.Applied);
        Assert.Same(image, result.Image);
        Assert.Contains("framing", result.Reason);
    }

    [Fact]
    public void LandscapeImage_IsLeftAlone()
    {
        var image = TestImages.Png(1000, 700, SKColors.Gray);
        Assert.False(ScanNormalizer.Normalize(image, CardGame.Riftbound, Rs40Calibration).Applied);
    }

    [Fact]
    public void ImageFarFromOneCard_IsLeftAlone()
    {
        // A whole-page 300 dpi scan is several cards, not one.
        var image = TestImages.Png(2550 / 4, 3300 / 4, SKColors.White);
        var result = ScanNormalizer.Normalize(image, CardGame.Mtg, Rs40Calibration with { DefaultDpi = 75 });
        Assert.False(result.Applied);
    }

    [Theory]
    [InlineData("0003", CardGame.Lorcana)]
    [InlineData("0033", CardGame.FinalFantasy)]
    [InlineData("0060", CardGame.Riftbound)]
    [InlineData("0068", CardGame.Cyberpunk)]
    public void NormalizedRs40Scan_LinesUpWithTheRicohScanOfTheSameCard(string card, CardGame game)
    {
        // The shift that best overlays the normalized RS40 scan on the Ricoh scan of the same card is a few
        // pixels at most (the Ricoh's own framing varies ±2–5 px card to card); unnormalized it is ~25 px.
        using var ricoh = ImageOps.Decode(Ricoh(card));
        using var norm = ImageOps.Decode(ScanNormalizer.Normalize(Rs40(card), game, Rs40Calibration).Image);
        var (dx, dy) = BestShift(ricoh, norm, 12);
        Assert.InRange(dx, -6, 6);
        Assert.InRange(dy, -8, 8);
    }

    // The integer shift (within ±range) of b that correlates best with a over the middle of the card.
    private static (int Dx, int Dy) BestShift(SKBitmap a, SKBitmap b, int range)
    {
        var pa = Luma(a); var pb = Luma(b);
        double best = double.MinValue; (int, int) at = (0, 0);
        for (int dy = -range; dy <= range; dy++)
            for (int dx = -range; dx <= range; dx++)
            {
                double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0; int n = 0;
                for (int y = a.Height / 5; y < a.Height * 4 / 5; y += 3)
                    for (int x = a.Width / 5; x < a.Width * 4 / 5; x += 3)
                    {
                        int bx = x + dx, by = y + dy;
                        if (bx < 0 || by < 0 || bx >= b.Width || by >= b.Height) continue;
                        double p = pa[y * a.Width + x], q = pb[by * b.Width + bx];
                        sa += p; sb += q; saa += p * p; sbb += q * q; sab += p * q; n++;
                    }
                var ncc = (sab - sa * sb / n) / Math.Sqrt((saa - sa * sa / n) * (sbb - sb * sb / n) + 1e-9);
                if (ncc > best) { best = ncc; at = (dx, dy); }
            }
        return at;
    }

    private static double[] Luma(SKBitmap bmp)
    {
        var px = ImageOps.GetBgra(bmp);
        var l = new double[bmp.Width * bmp.Height];
        for (int i = 0; i < l.Length; i++) l[i] = 0.114 * px[i * 4] + 0.587 * px[i * 4 + 1] + 0.299 * px[i * 4 + 2];
        return l;
    }

    [Theory]
    [InlineData("Ricoh", ScannerCalibrationProfiles.Fi8170Id)]
    [InlineData("RS40", ScannerCalibrationProfiles.Rs40Id)]
    public void Detection_RecognisesEverySampleScanner(string folder, string expected)
    {
        // Every one of the 75 scans fits its own scanner's framing and no other built-in's, with the
        // resolution the file records and with none recorded (read at the profile's default 300 dpi).
        foreach (var file in Directory.GetFiles(TestImages.Fixture("ScannerMargins", folder), "*.png"))
        {
            var bytes = File.ReadAllBytes(file);
            var measure = ScannerDetection.Measure(bytes)!;
            Assert.NotNull(measure.DpiX);
            foreach (var m in new[] { measure, measure with { DpiX = null, DpiY = null } })
            {
                var fits = ScannerDetection.Rank(m, CardGame.Mtg, ScannerCalibrationProfiles.BuiltIn);
                Assert.Equal([expected], fits.Select(p => p.Id));
            }
        }
    }

    [Fact]
    public void Detection_IgnoresWhatIsNotOneCard()
    {
        var builtIn = ScannerCalibrationProfiles.BuiltIn;
        Assert.Empty(ScannerDetection.Rank(new ScanMeasure(1061, 769, 300, 300), CardGame.Mtg, builtIn)); // landscape
        Assert.Empty(ScannerDetection.Rank(new ScanMeasure(2550, 3300, 300, 300), CardGame.Mtg, builtIn)); // a page
        Assert.Null(ScannerDetection.Measure([1, 2, 3]));
        // The same pixels at 600 dpi are half the size: not a card from either scanner.
        Assert.Empty(ScannerDetection.Rank(new ScanMeasure(769, 1061, 600, 600), CardGame.Mtg, builtIn));
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id,
            ScannerDetection.Rank(new ScanMeasure(1538, 2122, 600, 600), CardGame.Mtg, builtIn).Single().Id);
    }

    [Fact]
    public void ImageOps_ReadSize_MatchesTheDecodedSize()
    {
        var bytes = Rs40("0001");
        using var bmp = ImageOps.Decode(bytes);
        Assert.Equal((bmp.Width, bmp.Height), ImageOps.ReadSize(bytes));
        Assert.Null(ImageOps.ReadSize([1, 2, 3, 4]));
    }

    [Fact]
    public void ImageResolution_ReadsWhatTheScannersRecord()
    {
        Assert.Equal((300.0, 300.0), Round(ImageResolution.Read(Ricoh("0001"))));
        Assert.Equal((300.0, 300.0), Round(ImageResolution.Read(Rs40("0001"))));
        Assert.Null(ImageResolution.Read([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]));
    }

    [Fact]
    public void ImageResolution_ReadsJfifDensity()
    {
        // SOI, APP0 JFIF 1.01, units = dpi, 600 × 600, no thumbnail, EOI.
        byte[] jpeg =
        [
            0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00, 0x01, 0x01,
            0x01, 0x02, 0x58, 0x02, 0x58, 0x00, 0x00, 0xFF, 0xD9,
        ];
        Assert.Equal((600.0, 600.0), Round(ImageResolution.Read(jpeg)));
    }

    private static (double, double)? Round((double X, double Y)? d) =>
        d is { } v ? (Math.Round(v.X), Math.Round(v.Y)) : null;

    [Fact]
    public void ToneCurve_InterpolatesBetweenPoints()
    {
        var identity = Enumerable.Range(0, ToneCurve.Points).Select(ToneCurve.InputAt).ToArray();
        var lut = ToneCurve.Expand(identity);
        for (int v = 0; v < 256; v++) Assert.Equal(v, lut[v]);
        Assert.Throws<ArgumentException>(() => ToneCurve.Expand([0, 255]));
    }

    [Fact]
    public void BuiltInProfiles_AreWellFormed()
    {
        var profiles = ScannerCalibrationProfiles.BuiltIn;
        Assert.Equal(profiles.Count, profiles.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(profiles, p => p.Id == ScannerCalibrationProfiles.ReferenceId);
        Assert.Contains(profiles, p => p.Id == ScannerCalibrationProfiles.FallbackId);
        Assert.All(profiles, p => Assert.True(p.BuiltIn && p.Verified && p.Settings.Count > 0));
        foreach (var tone in profiles.Select(p => p.Calibration.Tone).OfType<ToneCurve>())
            foreach (var channel in new[] { tone.Red, tone.Green, tone.Blue })
            {
                Assert.Equal(ToneCurve.Points, channel.Length);
                Assert.True(channel.Zip(channel.Skip(1)).All(p => p.First <= p.Second), "tone curves never turn darker");
            }
    }

    [Fact]
    public void BuiltInProfiles_SettingsDownloadsShip()
    {
        // The files live in OmniCard.Web/wwwroot/downloads/scanner-settings; find the repo from the test output.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "OmniCard.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        foreach (var file in ScannerCalibrationProfiles.BuiltIn.Select(p => p.SettingsDownload).OfType<string>())
            Assert.True(File.Exists(Path.Combine(dir.FullName, "OmniCard.Web", "wwwroot", "downloads", "scanner-settings", file)), file);
    }
}

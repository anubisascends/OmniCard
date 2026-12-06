using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.Imaging;
using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Tests.Fakes;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// What earns a built-in scanner profile its "Verified" label: OCR reads its normalized sample scans the way
/// it reads the reference scanner's scans of the same cards. <c>TestData/ScannerMargins/cards.json</c> names
/// each sample card's game; both scans are read in the same run (so the test holds on Linux's Tesseract too),
/// and a card counts when the Ricoh scan gives a read. Measured on Windows: 65 of 67 RS40 cards read alike
/// (the 2 misses are single MTG collector reads, which the matcher's multi-pass vote and pHash recover);
/// without the profile, 12 of 67.
/// </summary>
public class ScannerProfileVerificationTests(ITestOutputHelper output)
{
    private const double MinAgreement = 0.90;

    [Fact]
    public async Task Rs40Profile_ReadsLikeTheReferenceScanner()
    {
        var cards = JsonSerializer.Deserialize<Dictionary<string, CardGame>>(
            File.ReadAllText(TestImages.Fixture("ScannerMargins", "cards.json")),
            new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        using var ocr = new OcrMatchingService(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            NullLogger<OcrMatchingService>.Instance);

        int read = 0, agreed = 0, rawAgreed = 0;
        var misses = new List<string>();
        foreach (var (n, game) in cards.OrderBy(c => c.Key))
        {
            var ricoh = File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "Ricoh", n + ".png"));
            var rs40 = File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "RS40", n + ".png"));
            var expected = await Read(ocr, ricoh, game);
            if (expected is null) continue;
            read++;

            var normalized = ScanNormalizer.Normalize(rs40, game, ScannerCalibrationProfiles.Rs40.Calibration);
            Assert.True(normalized.Applied, $"{n}: {normalized.Reason}");
            var actual = await Read(ocr, normalized.Image, game);
            if (actual == expected) agreed++;
            else misses.Add($"{n} {game}: Ricoh '{expected}', RS40 '{actual}'");
            if (await Read(ocr, rs40, game) == expected) rawAgreed++;
        }

        output.WriteLine($"RS40 normalized: {agreed}/{read} read like the Ricoh (raw RS40: {rawAgreed}/{read})");
        foreach (var m in misses) output.WriteLine("  " + m);
        Assert.True(read >= 40, $"only {read} sample cards gave a reference read");
        Assert.True(agreed >= read * MinAgreement, $"{agreed}/{read} agree (need {MinAgreement:P0})");
        Assert.True(agreed > rawAgreed, "normalizing must beat the raw scans");
    }

    /// <summary>The game's own printed-code reader, as the matcher uses it.</summary>
    private static async Task<string?> Read(OcrMatchingService ocr, byte[] image, CardGame game) => game switch
    {
        CardGame.Lorcana => (await ocr.ReadLorcanaCodeAsync(image)) is { Number: { } num } c ? $"{num}/{c.SetCode}/{c.Language}" : null,
        CardGame.Riftbound => (await ocr.DetectRiftboundCollectorNumberAsync(image)).CollectorNumber,
        CardGame.FinalFantasy => (await ocr.DetectCollectorNumberAsync(image, FinalFantasyService.OcrSpec)).CollectorNumber,
        CardGame.Cyberpunk => (await ocr.ReadCyberpunkCodeAsync(image)).CatalogNumber,
        CardGame.Mtg => (await ocr.DetectMtgSetAndNumberCandidatesAsync(image)).Reads
            .Select(r => $"{r.SetCode}#{r.CollectorNumber}").FirstOrDefault(),
        _ => throw new ArgumentOutOfRangeException(nameof(game), game, "no sample reader"),
    };
}

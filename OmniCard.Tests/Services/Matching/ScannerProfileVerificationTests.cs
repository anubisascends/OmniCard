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
[Trait("Category", ParallelImages.SlowCategory)]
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

        // The cards are read several at a time (ParallelImages); each one is compared on its own.
        var results = await ParallelImages.MapAsync(cards.OrderBy(c => c.Key).ToList(), c => CheckCard(ocr, c.Key, c.Value));
        var reads = results.Where(r => r.Read).ToList();
        int read = reads.Count, agreed = reads.Count(r => r.Miss is null), rawAgreed = reads.Count(r => r.RawAgreed);
        var misses = reads.Where(r => r.Miss is not null).Select(r => r.Miss!).ToList();

        output.WriteLine($"RS40 normalized: {agreed}/{read} read like the Ricoh (raw RS40: {rawAgreed}/{read})");
        foreach (var m in misses) output.WriteLine("  " + m);
        Assert.True(read >= 40, $"only {read} sample cards gave a reference read");
        Assert.True(agreed >= read * MinAgreement, $"{agreed}/{read} agree (need {MinAgreement:P0})");
        Assert.True(agreed > rawAgreed, "normalizing must beat the raw scans");
    }

    /// <param name="Read">The Ricoh scan gave a read (otherwise the card doesn't count).</param>
    /// <param name="Miss">Why the normalized RS40 scan read differently, or null when it read alike.</param>
    /// <param name="RawAgreed">The un-normalized RS40 scan read alike too.</param>
    private sealed record CardResult(bool Read, string? Miss, bool RawAgreed);

    private static async Task<CardResult> CheckCard(OcrMatchingService ocr, string n, CardGame game)
    {
        var ricoh = File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "Ricoh", n + ".png"));
        var rs40 = File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "RS40", n + ".png"));
        var expected = await Read(ocr, ricoh, game);
        if (expected is null) return new CardResult(false, null, false);

        var normalized = ScanNormalizer.Normalize(rs40, game, ScannerCalibrationProfiles.Rs40.Calibration);
        Assert.True(normalized.Applied, $"{n}: {normalized.Reason}");
        var actual = await Read(ocr, normalized.Image, game);
        var miss = actual == expected ? null : $"{n} {game}: Ricoh '{expected}', RS40 '{actual}'";
        return new CardResult(true, miss, await Read(ocr, rs40, game) == expected);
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

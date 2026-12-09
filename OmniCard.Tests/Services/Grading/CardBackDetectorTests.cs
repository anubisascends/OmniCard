using System.Text.Json;
using OmniCard.Imaging.Grading;
using OmniCard.Shared.Cards;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Services.Matching;

namespace OmniCard.Tests.Services.Grading;

/// <summary>
/// Telling duplex backs from fronts, and finding the card in real Ricoh fi-8170 scans
/// (<c>TestData/ScannerMargins/Ricoh</c>, mixed games). A front taken for a back would silently drop a card
/// from the scan list, so on the real fronts this must never happen.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class CardBackDetectorTests
{
    private static readonly byte[] MtgBack = SyntheticScans.MtgBack();

    [Fact]
    public void ScannedBack_IsRecognised_EitherWayUp()
    {
        Assert.True(CardBackDetector.Detect(SyntheticScans.Scan(), MtgBack, CardGame.Mtg).IsBack);
        Assert.True(CardBackDetector.Detect(SyntheticScans.Scan(rotate180: true), MtgBack, CardGame.Mtg).IsBack);
        Assert.True(CardBackDetector.Detect(SyntheticScans.Scan(dpi: 600), MtgBack, CardGame.Mtg).IsBack);
    }

    [Fact]
    public void WornBack_IsStillABack()
    {
        var worn = SyntheticScans.Scan(wear: new SyntheticWear
        {
            Whitening = [("bottom", 5, 58, 0.4), ("left", 5, 83, 0.4)],
            CornerRadiiMm = [4, 4, 4, 4],
            Scratches = [(20, 30, 45, 55, 0.25)],
        });
        Assert.True(CardBackDetector.Detect(worn, MtgBack, CardGame.Mtg).IsBack);
    }

    [Fact]
    public void PlainFront_IsNotABack()
    {
        var front = SyntheticScans.Scan(SyntheticScans.BorderedFace(3, 3, 3, 3));
        Assert.False(CardBackDetector.Detect(front, MtgBack, CardGame.Mtg).IsBack);
    }

    [Fact]
    public async Task RicohFronts_AreNeverTakenForAnyGamesBack()
    {
        var backs = Enum.GetValues<CardGame>()
            .Select(g => (Game: g, Bytes: CardBackAssetsForTests.Back(g)))
            .Where(b => b.Bytes is not null)
            .DistinctBy(b => CardBackAssets.Slug(b.Game))
            .ToList();
        Assert.True(backs.Count >= 8, "every game's card back is available");

        var files = Directory.GetFiles(TestImages.Fixture("ScannerMargins", "Ricoh"), "*.png").OrderBy(f => f).ToList();
        var hits = await ParallelImages.Map(files, f =>
        {
            var bytes = File.ReadAllBytes(f);
            return backs.Where(b => CardBackDetector.Detect(bytes, b.Bytes!, b.Game).IsBack)
                .Select(b => $"{Path.GetFileName(f)} as {b.Game}").ToList();
        });
        Assert.Empty(hits.SelectMany(h => h));
    }

    [Fact]
    public async Task RicohFronts_DarkBorderedCards_AreOutlinedAndGraded()
    {
        var cards = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(TestImages.Fixture("ScannerMargins", "cards.json")))!;
        // Lorcana, Riftbound and Cyberpunk fronts all have dark borders: every one must be found and graded.
        var dark = cards.Where(c => c.Value is "Lorcana" or "Riftbound" or "Cyberpunk").ToList();
        var results = await ParallelImages.Map(dark, c =>
        {
            var bytes = File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "Ricoh", c.Key + ".png"));
            return (c.Key, Estimate: ConditionGrader.Grade(new GradingInput(bytes, Enum.Parse<CardGame>(c.Value), Dpi: 300)));
        });

        Assert.All(results, r =>
        {
            Assert.True(r.Estimate.Condition is not null, $"{r.Key} was graded");
            Assert.True(r.Estimate.Axis(GradeAxis.Corners).Measured, $"{r.Key} corners");
            Assert.True(r.Estimate.Axis(GradeAxis.Edges).Measured, $"{r.Key} edges");
            // The Ricoh's leading edge sits flush with the image top: skipped and said so, never guessed.
            Assert.Contains(GradingLimitation.EdgeAtImageBorder, r.Estimate.Limitations);
        });
    }
}

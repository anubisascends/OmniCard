using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Sets;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>
/// A Disney Lorcana scan reads the bottom-left collector line ("54/204 • EN • 1") and hands the game service
/// the number with the printed set number alongside; the printed language marker becomes the copy's
/// language. Every number the passes read rides along for the image to settle. A card fed upside down is read
/// turned over, a Location fed sideways a quarter turned (with its landscape hashes for the art check); a read
/// counts only when the service's OCR phase decided. Never the MTG OCR the scan switch otherwise falls back to.
/// </summary>
public class WebScanLorcanaOcrTests
{
    private static byte[] PortraitPng()
        => OmniCard.Tests.Fakes.TestImages.Png(320, 440, SkiaSharp.SKColors.White);

    private static WebScanMatchingService Build(FakeOcr ocr, FakeGame game) =>
        new(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            ocr, [game], NullLogger<WebScanMatchingService>.Instance);

    [Fact]
    public async Task Read_PassesNumberAndSet_EnglishMarker()
    {
        var ocr = new FakeOcr { Codes = [new LorcanaPrintedCode("54/204", "EN", "1")] };
        var game = new FakeGame();

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Lorcana, isFoil: false);

        Assert.Equal("ocr-id", dto.GameCardId);
        var read = Assert.Single(game.Reads);
        Assert.Equal("54/204", read.CollectorNumber);
        Assert.Equal("1", read.SetCode);
        Assert.Equal("en", dto.Language);
        Assert.False(ocr.MtgCalled);
    }

    [Fact]
    public async Task PrintedLanguage_TagsTheCopy_OverTheSessionChoice()
    {
        var ocr = new FakeOcr { Codes = [new LorcanaPrintedCode("54/204", "FR", "1")] };

        var dto = await Build(ocr, new FakeGame()).MatchAsync(PortraitPng(), CardGame.Lorcana, isFoil: false, language: "de");

        Assert.Equal("fr", dto.Language);
        Assert.True(dto.LanguageDetected);
    }

    [Fact]
    public async Task NoRead_KeepsTheImageMatch()
    {
        var ocr = new FakeOcr { Codes = [LorcanaPrintedCode.Empty] };
        var game = new FakeGame();

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Lorcana, isFoil: false);

        Assert.Equal("phash-id", dto.GameCardId);
        Assert.Empty(game.Reads);
        Assert.False(ocr.MtgCalled);
    }

    [Fact]
    public async Task UpsideDown_IsReadOnTheRotatedRetry()
    {
        // Nothing matches the image or the line the right way up; turned over, the line reads.
        var ocr = new FakeOcr { Codes = [LorcanaPrintedCode.Empty, new LorcanaPrintedCode("6/204", "EN", "1")] };
        var game = new FakeGame { ImageMatches = false };

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Lorcana, isFoil: false);

        Assert.Equal("ocr-id", dto.GameCardId);
        var read = Assert.Single(game.Reads);
        Assert.Equal("6/204", read.CollectorNumber);
        Assert.Equal("1", read.SetCode);
    }

    [Fact]
    public async Task OtherReads_RideAlongForTheImage()
    {
        var code = new LorcanaPrintedCode("94/204", "EN", "2") { Alternates = [new LorcanaPrintedCode("54/204", "EN", "2")] };
        var game = new FakeGame();

        await Build(new FakeOcr { Codes = [code] }, game).MatchAsync(PortraitPng(), CardGame.Lorcana, isFoil: false);

        var read = Assert.Single(game.Reads);
        var other = Assert.Single(read.AlternateSetNumbers);
        Assert.Equal(("2", "54/204"), (other.SetCode, other.CollectorNumber));
        Assert.Equal(2, read.LandscapeImageHashes!().Count); // the scan turned either way
    }

    [Fact]
    public async Task Location_FedSideways_IsReadAQuarterTurned()
    {
        // Upright and turned over the line isn't there; a quarter turn shows the Location the right way up.
        var ocr = new FakeOcr { Codes = [LorcanaPrintedCode.Empty, LorcanaPrintedCode.Empty, new LorcanaPrintedCode("34/204", "EN", "9")] };
        var game = new FakeGame { ImageMatches = false };

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Lorcana, isFoil: false);

        Assert.Equal("ocr-id", dto.GameCardId);
        var read = Assert.Single(game.Reads);
        Assert.Equal(("34/204", "9"), (read.CollectorNumber, read.SetCode));
        Assert.Equal(2, read.LandscapeImageHashes!().Count); // the turned image and it turned over
    }

    [Fact]
    public async Task ReadThatDecidesNothing_KeepsTheImageMatch()
    {
        var game = new FakeGame { ReadDecides = false };

        var dto = await Build(new FakeOcr { Codes = [new LorcanaPrintedCode("54/204", "EN", "1")] }, game)
            .MatchAsync(PortraitPng(), CardGame.Lorcana, isFoil: false);

        Assert.Equal("phash-id", dto.GameCardId);
        Assert.False(dto.LanguageDetected); // an undecided read tags nothing
    }

    private sealed class FakeOcr : IOcrMatchingService
    {
        // One per call, in order; the last repeats.
        public List<LorcanaPrintedCode> Codes = [LorcanaPrintedCode.Empty];
        private int _calls;
        public bool MtgCalled;
        public Dictionary<string, ulong> SymbolHashes { get; set; } = [];
        public Task<OcrMatchResult> AnalyzeCardAsync(byte[] d) => Task.FromResult(new OcrMatchResult());
        public (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] d) => ([], 0);
        public Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] d, OcrCollectorSpec s) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] d)
        {
            MtgCalled = true;
            return Task.FromResult<(string?, string?, double)>((null, null, 0));
        }
        public Task<LorcanaPrintedCode> ReadLorcanaCodeAsync(byte[] d) =>
            Task.FromResult(Codes[Math.Min(_calls++, Codes.Count - 1)]);
    }

    private sealed class FakeGame : ICardGameService
    {
        public bool ImageMatches = true;
        public bool ReadDecides = true;
        public List<OcrMatchResult> Reads { get; } = [];
        public CardGame Game => CardGame.Lorcana;
        public MatchDiagnostics? LastMatchDiagnostics { get; private set; }

        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
            IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
        {
            var image = ImageMatches
                ? new CardMatch { Name = "pHash pick", SetCode = "1", CollectorNumber = "57/204", GameSpecificId = "phash-id" }
                : null;
            if (ocrResult?.CollectorNumber is null || !ReadDecides)
            {
                LastMatchDiagnostics = new MatchDiagnostics { DecisionPhase = image is null ? "NoMatch" : "PHashConfident" };
                return image;
            }
            Reads.Add(ocrResult);
            LastMatchDiagnostics = new MatchDiagnostics { DecisionPhase = "OcrCollectorNumber" };
            return new CardMatch { Name = "Rafiki - Mysterious Sage", SetCode = ocrResult.SetCode ?? "", CollectorNumber = ocrResult.CollectorNumber, GameSpecificId = "ocr-id" };
        }

        public decimal? GetCurrentPrice(string gameCardId, bool isFoil) => 1m;
        public Dictionary<string, decimal> GetCurrentPrices(IEnumerable<string> gameCardIds, bool isFoil) => gameCardIds.ToDictionary(i => i, _ => 1m);
        public Task DownloadBulkDataAsync(IProgress<string>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdatePricesAsync(IProgress<PriceUpdateProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task ComputeImageHashesAsync(bool forceAll = false, IProgress<string>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public List<CardMatch> SearchCards(string query, int maxResults = 20) => [];
        public List<CardMatch> GetPrintings(string cardName) => [];
        public void RecordCorrection(ulong scanHash, string correctCardId, ulong? artScanHash = null) { }
        public IReadOnlyList<SetInfo> GetAvailableSets() => [];
        public Task<List<SetCompletionSummary>> GetSetCompletionAsync(IEnumerable<CollectionCard> ownedCards, IProgress<string>? progress = null) => Task.FromResult(new List<SetCompletionSummary>());
        public List<MissingCard> GetMissingCards(string setCode, IEnumerable<string> ownedCollectorNumbers) => [];
        public List<SetCatalogCard> GetSetCards(string setCode) => [];
        public object? FindCardById(string gameCardId) => null;
    }
}

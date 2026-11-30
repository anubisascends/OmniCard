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
/// language. A card fed upside down is read on the 180° retry. Never the MTG OCR the scan switch otherwise
/// falls back to.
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
        public List<OcrMatchResult> Reads { get; } = [];
        public CardGame Game => CardGame.Lorcana;
        public MatchDiagnostics? LastMatchDiagnostics => null;

        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
            IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
        {
            if (ocrResult?.CollectorNumber is null)
                return ImageMatches
                    ? new CardMatch { Name = "pHash pick", SetCode = "1", CollectorNumber = "57/204", GameSpecificId = "phash-id" }
                    : null;
            Reads.Add(ocrResult);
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

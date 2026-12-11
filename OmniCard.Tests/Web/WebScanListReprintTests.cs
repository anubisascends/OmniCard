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
/// The List (plst) path of the MTG scan: when the Planeswalker glyph is detected, the plst printing is
/// asked of the game's <see cref="IListReprintResolver"/> (collector-line reads, then art); when it can't
/// tell, the original printing the rest of the pipeline identifies is mapped to its plst copy. When plst
/// doesn't have the card the match stays the original and the DTO is flagged so the reviewer can check the
/// price. Drives detection + resolver with fakes so the wiring is exercised without a live catalog
/// (the resolver itself: ListReprintResolutionTests).
/// </summary>
public class WebScanListReprintTests
{
    private static byte[] PortraitPng()
        => OmniCard.Tests.Fakes.TestImages.Png(320, 440, SkiaSharp.SKColors.White);

    private static WebScanMatchingService Build(FakeOcr ocr, FakeGame game) =>
        new(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            ocr, [game], NullLogger<WebScanMatchingService>.Instance);

    [Fact]
    public async Task GlyphDetected_ReadNamesPlst_AndFlags()
    {
        var ocr = new FakeOcr { ListPresent = true, Set = "THB", Num = "172" };
        var game = new FakeGame { PlstByRead = true };
        var svc = Build(ocr, game);

        var dto = await svc.MatchAsync(PortraitPng(), CardGame.Mtg, isFoil: false);

        Assert.True(dto.IsListReprint);
        Assert.False(dto.ListReprintUnresolved);
        Assert.Equal("plst", dto.SetCode);
        Assert.Equal("plst-id", dto.GameCardId);
        // The resolver got the printed read (the plst key is built from it there).
        Assert.Contains(game.ListReads, r => r.SetCode == "THB" && r.CollectorNumber == "172");
    }

    [Fact]
    public async Task GlyphDetected_OcrFailed_StillMatchesWithinPlst()
    {
        // The collector line didn't OCR, but the glyph did — the resolver places it by art.
        var ocr = new FakeOcr { ListPresent = true, Set = null, Num = null };
        var game = new FakeGame { PlstByArt = true };
        var svc = Build(ocr, game);

        var dto = await svc.MatchAsync(PortraitPng(), CardGame.Mtg, isFoil: false);

        Assert.True(dto.IsListReprint);
        Assert.False(dto.ListReprintUnresolved);
        Assert.Equal("plst", dto.SetCode);
        Assert.Empty(game.ListReads);
    }

    [Fact]
    public async Task GlyphDetected_ImageUnsure_OriginalPrintingMapsToItsListCopy()
    {
        // Neither read nor art placed it in plst, but the pipeline identified the original printing.
        var ocr = new FakeOcr { ListPresent = true, Set = "THB", Num = "172" };
        var game = new FakeGame { PlstVersionOfOriginal = true };
        var svc = Build(ocr, game);

        var dto = await svc.MatchAsync(PortraitPng(), CardGame.Mtg, isFoil: false);

        Assert.False(dto.ListReprintUnresolved);
        Assert.Equal("plst", dto.SetCode);
        Assert.Equal("THB", game.VersionAskedFor?.SetCode);
    }

    [Fact]
    public async Task GlyphDetected_PlstMissing_FallsBackToOriginal_AndFlagsUnresolved()
    {
        var ocr = new FakeOcr { ListPresent = true, Set = "THB", Num = "172" };
        var game = new FakeGame();
        var svc = Build(ocr, game);

        var dto = await svc.MatchAsync(PortraitPng(), CardGame.Mtg, isFoil: false);

        Assert.True(dto.IsListReprint);
        Assert.True(dto.ListReprintUnresolved);
        Assert.Equal("THB", dto.SetCode); // fell back to the original printing
    }

    [Fact]
    public async Task NoGlyph_NoRemap_NoFlags()
    {
        var ocr = new FakeOcr { ListPresent = false, Set = "THB", Num = "172" };
        var game = new FakeGame { PlstByRead = true, PlstByArt = true, PlstVersionOfOriginal = true };
        var svc = Build(ocr, game);

        var dto = await svc.MatchAsync(PortraitPng(), CardGame.Mtg, isFoil: false);

        Assert.False(dto.IsListReprint);
        Assert.False(dto.ListReprintUnresolved);
        Assert.Equal("THB", dto.SetCode);
        Assert.False(game.ListAsked);
        Assert.Null(game.VersionAskedFor);
    }

    // --- fakes ---

    private sealed class FakeOcr : IOcrMatchingService
    {
        public bool ListPresent;
        public string? Set;
        public string? Num;
        public Dictionary<string, ulong> SymbolHashes { get; set; } = [];
        public Task<OcrMatchResult> AnalyzeCardAsync(byte[] d) => Task.FromResult(new OcrMatchResult());
        public (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] d) => ([], 0);
        public Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] d, OcrCollectorSpec s) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] d) => Task.FromResult((Set, Num, 0.9));
        public Task<(bool Present, double Confidence)> DetectMtgListSymbolAsync(byte[] d) => Task.FromResult((ListPresent, 0.9));
    }

    private sealed class FakeGame : ICardGameService, IListReprintResolver
    {
        public bool PlstByRead, PlstByArt, PlstVersionOfOriginal;
        public bool ListAsked;
        public readonly List<MtgPrintedIdentity> ListReads = [];
        public CardMatch? VersionAskedFor;

        public CardGame Game => CardGame.Mtg;
        public MatchDiagnostics? LastMatchDiagnostics => null;

        private static CardMatch PlstCard => new() { Name = "Card", SetCode = "plst", CollectorNumber = "THB-172", GameSpecificId = "plst-id" };

        public CardMatch? FindListReprint(ulong imageHash, ulong[]? artHashes, IReadOnlyList<MtgPrintedIdentity> reads,
            IReadOnlyCollection<ulong>? otherImageHashes = null)
        {
            ListAsked = true;
            ListReads.AddRange(reads);
            return (PlstByRead && reads.Count > 0) || PlstByArt ? PlstCard : null;
        }

        public CardMatch? FindListVersionOf(CardMatch original, ulong[]? artHashes)
        {
            VersionAskedFor = original;
            return PlstVersionOfOriginal ? PlstCard : null;
        }

        // The original-set lookup: a (set, collector) read names its printing; without one, nothing.
        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
            IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
            => ocrResult?.SetCode is null ? null
                : new CardMatch { Name = "Card", SetCode = ocrResult.SetCode, CollectorNumber = ocrResult.CollectorNumber ?? "", GameSpecificId = "orig-id" };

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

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
/// A Sorcery: Contested Realm scan reads the card's name (no set code or number is printed) and hands the reads to
/// the game service, with the scan as fed and turned half way; only a match the name decided replaces the image
/// match, and its runners-up reach the scan result for the reviewer. Never the MTG OCR the scan switch otherwise
/// falls back to.
/// </summary>
public class WebScanSorceryTests
{
    private static byte[] PortraitPng()
        => OmniCard.Tests.Fakes.TestImages.Png(320, 440, SkiaSharp.SKColors.White);

    private static WebScanMatchingService Build(FakeOcr ocr, FakeGame game) =>
        new(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            ocr, [game], NullLogger<WebScanMatchingService>.Instance);

    [Fact]
    public async Task NameDecides_AlternativesReachTheResult()
    {
        var ocr = new FakeOcr { Reads = ["Scorched Earth"] };
        var game = new FakeGame { NameDecides = true };

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Sorcery, isFoil: false);

        Assert.Equal("beta-id", dto.GameCardId);
        Assert.Equal(40, dto.Confidence);
        var alt = Assert.Single(dto.Alternatives!);
        Assert.Equal(("alpha-id", "A", "Scorched Earth"), (alt.GameCardId, alt.SetCode, alt.Name));
        Assert.All(game.Reads, r => Assert.Equal(["Scorched Earth"], r.NameReads));
        Assert.False(ocr.MtgCalled);
    }

    [Fact]
    public async Task ReadsAreWeighed_AsFed_AndTurnedHalfWay()
    {
        var ocr = new FakeOcr { Reads = ["Scorched Earth"] };
        var game = new FakeGame { NameDecides = true };

        await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Sorcery, isFoil: false);

        // Three border trims of the scan as fed, three of it turned over.
        Assert.Equal(6, game.Reads.Count);
    }

    [Fact]
    public async Task NameDecidesNothing_KeepsTheImageMatch()
    {
        var ocr = new FakeOcr { Reads = ["ee ws ae"] };
        var game = new FakeGame { NameDecides = false };

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Sorcery, isFoil: false);

        Assert.Equal("phash-id", dto.GameCardId);
        Assert.Null(dto.Alternatives);
    }

    [Fact]
    public async Task NoRead_KeepsTheImageMatch()
    {
        var ocr = new FakeOcr { Reads = [] };
        var game = new FakeGame { NameDecides = true };

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Sorcery, isFoil: false);

        Assert.Equal("phash-id", dto.GameCardId);
        Assert.Empty(game.Reads);
        Assert.False(ocr.MtgCalled);
    }

    private sealed class FakeOcr : IOcrMatchingService
    {
        public IReadOnlyList<string> Reads = [];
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
        public Task<IReadOnlyList<string>> ReadSorceryNamesAsync(byte[] d) => Task.FromResult(Reads);
    }

    private sealed class FakeGame : ICardGameService
    {
        public bool NameDecides;
        public List<OcrMatchResult> Reads { get; } = [];
        public CardGame Game => CardGame.Sorcery;
        public MatchDiagnostics? LastMatchDiagnostics { get; private set; }

        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
            IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
        {
            var image = new CardMatch { Name = "pHash pick", SetCode = "B", GameSpecificId = "phash-id", Confidence = 60 };
            if (ocrResult is not { NameReads.Count: > 0 })
            {
                LastMatchDiagnostics = new MatchDiagnostics { DecisionPhase = "PHashConfident" };
                return image;
            }
            Reads.Add(ocrResult);
            if (!NameDecides)
            {
                LastMatchDiagnostics = new MatchDiagnostics { DecisionPhase = "PHashConfident" };
                return image;
            }
            LastMatchDiagnostics = new MatchDiagnostics { DecisionPhase = "OcrName" };
            return new CardMatch
            {
                Name = "Scorched Earth", SetCode = "B", SetName = "Beta", GameSpecificId = "beta-id", Confidence = 40,
                Alternatives = [new CardMatch { Name = "Scorched Earth", SetCode = "A", SetName = "Alpha", GameSpecificId = "alpha-id", Confidence = 38 }],
            };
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

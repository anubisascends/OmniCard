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
/// A Pokémon scan reads the Scarlet &amp; Violet code line ("[POR EN] 057/088") and hands the game service the
/// set code, the number and every other number read; only a lookup the read decided stands. A code line whose
/// number names nothing lets the image pick within the read set (never a two-letter read: it lost a letter). No
/// code line (older cards) falls back to the plain number read. Never the MTG OCR.
/// </summary>
public class WebScanPokemonOcrTests
{
    private static byte[] PortraitPng()
        => OmniCard.Tests.Fakes.TestImages.Png(320, 440, SkiaSharp.SKColors.White);

    private static WebScanMatchingService Build(FakeOcr ocr, FakeGame game) =>
        new(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            ocr, [game], NullLogger<WebScanMatchingService>.Instance);

    [Fact]
    public async Task CodeLine_PassesSetNumberAndAlternates()
    {
        var ocr = new FakeOcr { Code = new PokemonPrintedCode("POR", "EN", "57", "88") { AlternateNumbers = ["51/88"] } };
        var game = new FakeGame();

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Pokemon, isFoil: false);

        Assert.Equal("ocr-id", dto.GameCardId);
        var read = Assert.Single(game.Reads);
        Assert.Equal("57/88", read.CollectorNumber);
        Assert.Equal("POR", read.SetCode);
        Assert.Equal(["51/88"], read.CollectorTexts);
        Assert.Equal("en", dto.Language);
        Assert.False(ocr.PlainNumberRead);
        Assert.False(ocr.MtgCalled);
    }

    [Fact]
    public async Task NumberNamesNothing_ImagePicksWithinTheReadSet()
    {
        var ocr = new FakeOcr { Code = new PokemonPrintedCode("POR", "EN", "999", "88") };
        var game = new FakeGame { ReadResolves = false };

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Pokemon, isFoil: false);

        Assert.Equal("in-set-id", dto.GameCardId);
        Assert.Contains(game.SetFilters, f => f is not null && f.SetEquals(["POR"]));
        Assert.False(ocr.PlainNumberRead);
    }

    [Fact]
    public async Task TwoLetterRead_WithoutANumber_FallsBackToThePlainRead()
    {
        // "CR": the image must not be held to a set that may not exist (or an older two-letter one).
        var ocr = new FakeOcr { Code = new PokemonPrintedCode("CR", null, null, null) };
        var game = new FakeGame();

        await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Pokemon, isFoil: false);

        Assert.DoesNotContain(game.SetFilters, f => f is not null && f.Contains("CR"));
        Assert.True(ocr.PlainNumberRead);
    }

    [Fact]
    public async Task NoCodeLine_FallsBackToThePlainRead()
    {
        var ocr = new FakeOcr { Code = PokemonPrintedCode.Empty, PlainNumber = "17/142" };
        var game = new FakeGame();

        var dto = await Build(ocr, game).MatchAsync(PortraitPng(), CardGame.Pokemon, isFoil: false);

        Assert.True(ocr.PlainNumberRead);
        Assert.Equal("ocr-id", dto.GameCardId);
        Assert.Null(Assert.Single(game.Reads).SetCode);
        Assert.False(ocr.MtgCalled);
    }

    private sealed class FakeOcr : IOcrMatchingService
    {
        public PokemonPrintedCode Code = PokemonPrintedCode.Empty;
        public string? PlainNumber;
        public bool PlainNumberRead, MtgCalled;
        public Dictionary<string, ulong> SymbolHashes { get; set; } = [];
        public Task<OcrMatchResult> AnalyzeCardAsync(byte[] d) => Task.FromResult(new OcrMatchResult());
        public (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] d) => ([], 0);
        public Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] d, OcrCollectorSpec s)
        {
            PlainNumberRead = true;
            return Task.FromResult<(string?, double)>((PlainNumber, PlainNumber is null ? 0 : 0.9));
        }
        public Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] d)
        {
            MtgCalled = true;
            return Task.FromResult<(string?, string?, double)>((null, null, 0));
        }
        public Task<PokemonPrintedCode> ReadPokemonCodeAsync(byte[] d) => Task.FromResult(Code);
    }

    private sealed class FakeGame : ICardGameService
    {
        public bool ReadResolves = true;
        public List<OcrMatchResult> Reads { get; } = [];
        public List<IReadOnlySet<string>?> SetFilters { get; } = [];
        public CardGame Game => CardGame.Pokemon;
        public MatchDiagnostics? LastMatchDiagnostics { get; private set; }

        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
            IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
        {
            SetFilters.Add(setFilter);
            if (ocrResult?.CollectorNumber is not null && ReadResolves)
            {
                Reads.Add(ocrResult);
                LastMatchDiagnostics = new MatchDiagnostics { DecisionPhase = "OcrCollectorNumber" };
                return new CardMatch { Name = "Doublade", SetCode = ocrResult.SetCode ?? "", CollectorNumber = ocrResult.CollectorNumber, GameSpecificId = "ocr-id" };
            }
            LastMatchDiagnostics = new MatchDiagnostics { DecisionPhase = "PHashConfident" };
            return setFilter is { Count: 1 }
                ? new CardMatch { Name = "In-set pick", SetCode = setFilter.Single(), CollectorNumber = "1/88", GameSpecificId = "in-set-id" }
                : new CardMatch { Name = "pHash pick", SetCode = "BS", CollectorNumber = "4/102", GameSpecificId = "phash-id" };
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

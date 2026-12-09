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
using SkiaSharp;

namespace OmniCard.Tests.Web;

/// <summary>
/// A Star Wars: Unlimited scan is matched by image only (never the MTG set/number OCR the scan switch otherwise
/// falls back to). Leaders and Bases are landscape and come off a sheet-fed scanner sideways, so when the
/// upright match is weak the scan is tried a quarter turn each way and a landscape card's art is accepted.
/// </summary>
public class WebScanStarWarsUnlimitedTests
{
    // Portrait frame with ink in one corner, so every rotation hashes differently.
    private static readonly byte[] Scan = OmniCard.Tests.Fakes.TestImages.Png(320, 440, SKColors.White,
        c => c.DrawRect(new SKRect(0, 0, 160, 150), OmniCard.Tests.Fakes.TestImages.Fill(SKColors.Black)));

    private static readonly PerceptualHashService Hasher = new(NullLogger<PerceptualHashService>.Instance);

    private static ulong RotatedHash(int degrees)
    {
        using var bmp = ImageOps.Decode(Scan);
        using var rotated = ImageOps.Rotate(bmp, degrees);
        return Hasher.ComputeHash(new MemoryStream(ImageOps.EncodePng(rotated)));
    }

    private static WebScanMatchingService Build(FakeOcr ocr, FakeGame game) =>
        new(Hasher, ocr, [game], NullLogger<WebScanMatchingService>.Instance);

    [Theory]
    [InlineData("Leader")]
    [InlineData("Base")]
    public async Task WeakUprightMatch_SidewaysLandscapeCard_MatchesByRotatedArt(string cardType)
    {
        var ocr = new FakeOcr();
        var game = new FakeGame(uprightConfidence: 20, rotatedHash: RotatedHash(90), rotatedType: cardType);

        var dto = await Build(ocr, game).MatchAsync(Scan, CardGame.StarWarsUnlimited, isFoil: false);

        Assert.Equal("landscape-id", dto.GameCardId);
        Assert.False(ocr.MtgCalled);
    }

    [Fact]
    public async Task ConfidentUprightMatch_IsKept()
    {
        var game = new FakeGame(uprightConfidence: 90, rotatedHash: RotatedHash(90), rotatedType: "Leader");

        var dto = await Build(new FakeOcr(), game).MatchAsync(Scan, CardGame.StarWarsUnlimited, isFoil: false);

        Assert.Equal("upright-id", dto.GameCardId);
    }

    [Fact]
    public async Task RotatedPortraitCard_IsNeverAccepted()
    {
        var game = new FakeGame(uprightConfidence: 20, rotatedHash: RotatedHash(270), rotatedType: "Unit");

        var dto = await Build(new FakeOcr(), game).MatchAsync(Scan, CardGame.StarWarsUnlimited, isFoil: false);

        Assert.Equal("upright-id", dto.GameCardId);
    }

    [Fact]
    public async Task CodeLine_PassesSetNumberAlternatesAndLanguage()
    {
        var ocr = new FakeOcr { Code = new StarWarsUnlimitedPrintedCode("TS26", "FR", "1", "84") { AlternateNumbers = ["17/84"] } };
        var game = new FakeGame(uprightConfidence: 90, rotatedHash: RotatedHash(90), rotatedType: "Leader");

        var dto = await Build(ocr, game).MatchAsync(Scan, CardGame.StarWarsUnlimited, isFoil: false);

        Assert.Equal("ocr-id", dto.GameCardId);
        var read = Assert.Single(game.Reads);
        Assert.Equal("1/84", read.CollectorNumber);
        Assert.Equal("TS26", read.SetCode);
        Assert.Equal(["17/84"], read.CollectorTexts);
        Assert.Equal("fr", dto.Language);
        Assert.False(ocr.MtgCalled);
    }

    [Fact]
    public async Task CodeLine_ReadOnlyOnceTurned_StillResolves()
    {
        // Nothing reads upright; the quarter turn finds the line (a base fed sideways).
        var ocr = new FakeOcr { Code = new StarWarsUnlimitedPrintedCode("TS26", "EN", "10", "84"), ReadFromCall = 1 };
        var game = new FakeGame(uprightConfidence: 20, rotatedHash: RotatedHash(90), rotatedType: "Base");

        var dto = await Build(ocr, game).MatchAsync(Scan, CardGame.StarWarsUnlimited, isFoil: false);

        Assert.Equal("ocr-id", dto.GameCardId);
        Assert.Equal("10/84", Assert.Single(game.Reads).CollectorNumber);
    }

    [Fact]
    public void IsLandscape_LeadersAndBases()
    {
        Assert.True(OmniCard.CardMatching.Games.StarWarsUnlimitedService.IsLandscape(new TcgCsvCard { CardType = "Leader" }));
        Assert.True(OmniCard.CardMatching.Games.StarWarsUnlimitedService.IsLandscape(new TcgCsvCard { CardType = "Base" }));
        Assert.False(OmniCard.CardMatching.Games.StarWarsUnlimitedService.IsLandscape(new TcgCsvCard { CardType = "Unit" }));
        Assert.False(OmniCard.CardMatching.Games.StarWarsUnlimitedService.IsLandscape(null));
    }

    private sealed class FakeOcr : IOcrMatchingService
    {
        public StarWarsUnlimitedPrintedCode Code = StarWarsUnlimitedPrintedCode.Empty;
        public int ReadFromCall;   // the code is read from this call on (0 = upright)
        public int Calls;
        public Task<StarWarsUnlimitedPrintedCode> ReadStarWarsUnlimitedCodeAsync(byte[] d) =>
            Task.FromResult(Calls++ >= ReadFromCall ? Code : StarWarsUnlimitedPrintedCode.Empty);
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
    }

    /// <summary>Every upright hash finds a portrait card at <c>uprightConfidence</c>; only the one rotated hash
    /// finds the <c>rotatedType</c> card, confidently.</summary>
    private sealed class FakeGame(double uprightConfidence, ulong rotatedHash, string rotatedType) : ICardGameService
    {
        private readonly HashSet<ulong> _otherRotations = [RotatedHash(90), RotatedHash(270)];

        public CardGame Game => CardGame.StarWarsUnlimited;
        public MatchDiagnostics? LastMatchDiagnostics { get; private set; }
        public List<OcrMatchResult> Reads { get; } = [];

        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
            IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
        {
            LastMatchDiagnostics = new MatchDiagnostics();
            if (ocrResult?.CollectorNumber is { } number)
            {
                Reads.Add(ocrResult);
                LastMatchDiagnostics.DecisionPhase = "OcrCollectorNumber";
                return new CardMatch { Name = "Read card", SetCode = ocrResult.SetCode ?? "", CollectorNumber = number, GameSpecificId = "ocr-id", Confidence = 100 };
            }
            if (imageHash == rotatedHash)
                return new CardMatch
                {
                    Name = "Darth Vader - Dark Lord of the Sith", SetCode = "SOR", CollectorNumber = "010",
                    GameSpecificId = "landscape-id", Confidence = 85, Source = new TcgCsvCard { CardType = rotatedType },
                };
            if (_otherRotations.Contains(imageHash)) return null;
            return new CardMatch
            {
                Name = "Some Unit", SetCode = "SOR", CollectorNumber = "100",
                GameSpecificId = "upright-id", Confidence = uprightConfidence, Source = new TcgCsvCard { CardType = "Unit" },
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

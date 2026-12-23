using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Settings;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>
/// A Final Fantasy TCG scan is checked for a Premium foil against its matched card's cached catalog art
/// (<see cref="FinalFantasyFoilDetector"/>): a clear verdict replaces the scan's foil setting, takes the Premium
/// finish and prices the copy in that finish; a photo keeps its setting.
/// </summary>
public sealed class WebScanFinalFantasyFoilTests : IDisposable
{
    private const decimal FoilPrice = 4m, NonFoilPrice = 0.25m;
    private readonly string _data = Path.Combine(Path.GetTempPath(), "omnicard-fftcg-foil-" + Guid.NewGuid().ToString("N"));

    public WebScanFinalFantasyFoilTests()
    {
        var art = Path.Combine(_data, "card-images", "FinalFantasy");
        Directory.CreateDirectory(art);
        File.Copy(Sample("art-30-008C.jpg"), Path.Combine(art, "zidane.jpg"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_data, recursive: true); } catch (IOException) { }
    }

    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", "FinalFantasyFoil", name);

    private Task<ScanMatchDto> Match(string scan, bool isFoil, bool photo = false, bool withArt = true)
    {
        var cache = withArt
            ? new CardImageCacheService(Mock.Of<IDataPathService>(d => d.DataDirectory == _data),
                new OmniCard.Tests.Services.Ebay.StubHttpClientFactory(), NullLogger<CardImageCacheService>.Instance)
            : null;
        var matcher = new WebScanMatchingService(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            new NoOcr(), [new FakeGame()], NullLogger<WebScanMatchingService>.Instance, cache);
        return matcher.MatchAsync(File.ReadAllBytes(Sample(scan)), CardGame.FinalFantasy, isFoil, photo: photo);
    }

    [Fact]
    public async Task PremiumFoil_OverridesANonFoilSetting_TakesPremium_AndTheFoilPrice()
    {
        var dto = await Match("foil-30-008C.jpg", isFoil: false);
        Assert.True(dto.FoilDetected);
        Assert.Equal("Premium", dto.FoilType);
        Assert.Equal(FoilPrice, dto.MarketPrice);
        Assert.True(dto.MarketPriceFoil);
    }

    [Fact]
    public async Task PlainCard_OverridesAFoilSetting()
    {
        var dto = await Match("plain-30-008C.jpg", isFoil: true);
        Assert.False(dto.FoilDetected);
        Assert.Null(dto.FoilType);
        Assert.Equal(NonFoilPrice, dto.MarketPrice);
        Assert.False(dto.MarketPriceFoil);
    }

    [Fact]
    public async Task Photo_KeepsTheScanSetting()
    {
        var dto = await Match("foil-30-008C.jpg", isFoil: false, photo: true);
        Assert.Null(dto.FoilDetected);
        Assert.Equal(NonFoilPrice, dto.MarketPrice);
    }

    [Fact]
    public async Task NoArtCache_KeepsTheScanSetting()
    {
        var dto = await Match("foil-30-008C.jpg", isFoil: false, withArt: false);
        Assert.Null(dto.FoilDetected);
    }

    [Fact]
    public async Task GetPrices_PricesTheAskedFinish()
    {
        var matcher = new WebScanMatchingService(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            new NoOcr(), [new FakeGame()], NullLogger<WebScanMatchingService>.Instance);
        Assert.Equal(FoilPrice, (await matcher.GetPricesAsync(CardGame.FinalFantasy, ["732435"], foil: true))["732435"]);
        Assert.Equal(NonFoilPrice, (await matcher.GetPricesAsync(CardGame.FinalFantasy, ["732435"], foil: false))["732435"]);
        Assert.Empty(await matcher.GetPricesAsync(CardGame.Mtg, ["732435"], foil: false));
    }

    // --- fakes ---

    private sealed class NoOcr : IOcrMatchingService
    {
        public Dictionary<string, ulong> SymbolHashes { get; set; } = [];
        public Task<OcrMatchResult> AnalyzeCardAsync(byte[] d) => Task.FromResult(new OcrMatchResult());
        public (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] d) => ([], 0);
        public Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] d, OcrCollectorSpec s) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] d) => Task.FromResult<(string?, string?, double)>((null, null, 0));
        public Task<bool?> DetectMtgFoilMarkerAsync(byte[] d) => Task.FromResult<bool?>(null);
    }

    private sealed class FakeGame : ICardGameService
    {
        public CardGame Game => CardGame.FinalFantasy;
        public MatchDiagnostics? LastMatchDiagnostics => null;

        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
            IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null) =>
            new()
            {
                Name = "Zidane", SetCode = "30", CollectorNumber = "30-008C", GameSpecificId = "732435",
                ImageUri = "/card-images/FinalFantasy/zidane.jpg", Confidence = 90,
            };

        public decimal? GetCurrentPrice(string gameCardId, bool isFoil) => isFoil ? FoilPrice : NonFoilPrice;
        public Dictionary<string, decimal> GetCurrentPrices(IEnumerable<string> gameCardIds, bool isFoil) =>
            gameCardIds.ToDictionary(i => i, _ => isFoil ? FoilPrice : NonFoilPrice);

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

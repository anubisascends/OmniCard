using OmniCard.CardMatching.Sealed;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;

namespace OmniCard.Tests.Fakes;

/// <summary>An in-memory sealed catalog for controller and link tests (the real one is
/// <see cref="SealedCatalogService"/>, tested against faked TCGCSV responses).</summary>
public sealed class FakeSealedCatalog : ISealedCatalogService
{
    public List<SealedCatalogProduct> Products { get; } = [];

    public FakeSealedCatalog Add(int productId, CardGame game, string name, string setCode = "SET",
        decimal? market = null, string? upc = null, string? image = null)
    {
        Products.Add(new SealedCatalogProduct
        {
            ProductId = productId,
            Game = game,
            Name = name,
            SetCode = setCode,
            SetName = setCode + " set",
            Category = SealedCategoryGuesser.Guess(name),
            MarketPrice = market,
            Upc = upc,
            ImageUrl = image ?? $"https://img/{productId}.jpg",
            PriceUpdatedAt = market is null ? null : new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        });
        return this;
    }

    public bool Supports(CardGame game) => true;

    /// <summary>When set, each refresh adds "Game sealed".</summary>
    public List<string>? Log { get; set; }

    public Task<int> RefreshAsync(CardGame game, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (Log is { } log) lock (log) log.Add($"{game} sealed");
        return Task.FromResult(Products.Count(p => p.Game == game));
    }

    public IReadOnlyList<SealedCatalogProduct> Search(CardGame? game, string query, int take = 25) =>
        Products.Where(p => game is null || p.Game == game)
            .Where(p => query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .All(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Take(take).ToList();

    public IReadOnlyList<SealedCatalogProduct> All(CardGame game) => Products.Where(p => p.Game == game).ToList();

    public SealedCatalogProduct? Get(int productId) => Products.FirstOrDefault(p => p.ProductId == productId);

    public IReadOnlyDictionary<int, SealedCatalogProduct> GetMany(IEnumerable<int> productIds)
    {
        var ids = productIds.ToHashSet();
        return Products.Where(p => ids.Contains(p.ProductId)).ToDictionary(p => p.ProductId);
    }

    public IReadOnlyList<SealedCatalogProduct> FindByUpc(string upc) =>
        Products.Where(p => p.Upc is not null && SealedCatalogService.UpcKey(p.Upc) == SealedCatalogService.UpcKey(upc)).ToList();

    public IReadOnlyDictionary<CardGame, int> Counts() =>
        Products.GroupBy(p => p.Game).ToDictionary(g => g.Key, g => g.Count());
}

/// <summary>A barcode database that knows a fixed set of titles (null = not found).</summary>
public sealed class FakeUpcLookup(Dictionary<string, string>? titles = null) : IUpcLookupService
{
    public List<string> Requested { get; } = [];

    public Task<UpcLookupResult?> LookupAsync(string upc, CancellationToken cancellationToken = default)
    {
        Requested.Add(upc);
        return Task.FromResult(titles is not null && titles.TryGetValue(upc, out var title)
            ? new UpcLookupResult(title, null, null, null, null)
            : null);
    }
}

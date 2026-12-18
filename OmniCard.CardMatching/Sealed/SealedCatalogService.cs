using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;

namespace OmniCard.CardMatching.Sealed;

/// <summary>
/// The sealed-product catalog: every game's TCGplayer sealed products (boxes, packs, bundles, decks, cases)
/// with their market and low prices, downloaded from TCGCSV into <see cref="SealedCatalogDbContext"/>.
/// A product is sealed when TCGplayer gives it neither a card number nor a rarity. A refresh replaces one
/// game's rows; the set code is the game catalog's own code for the set (matched by set name, then by code)
/// so a linked box sits beside the game's singles, else TCGplayer's abbreviation.
/// </summary>
public sealed class SealedCatalogService(
    IHttpClientFactory httpClientFactory,
    IDbContextFactory<SealedCatalogDbContext> dbFactory,
    IEnumerable<ICardGameService> games,
    ILogger<SealedCatalogService> logger) : ISealedCatalogService
{
    /// <summary>TCGCSV (TCGplayer) category of each game's English products.</summary>
    public static readonly IReadOnlyDictionary<CardGame, int> Categories = new Dictionary<CardGame, int>
    {
        [CardGame.Mtg] = 1,
        [CardGame.YuGiOh] = 2,
        [CardGame.Pokemon] = 3,
        [CardGame.Digimon] = 63,
        [CardGame.FinalFantasy] = 24,
        [CardGame.FleshAndBlood] = 62,
        [CardGame.OnePiece] = 68,
        [CardGame.Lorcana] = 71,
        [CardGame.StarWarsUnlimited] = 79,
        [CardGame.Gundam] = 86,
        [CardGame.Sorcery] = 77,
        [CardGame.UnionArena] = 81,
        [CardGame.Riftbound] = 89,
        [CardGame.Cyberpunk] = 92,
    };

    private readonly Dictionary<CardGame, ICardGameService> _games = games.ToDictionary(g => g.Game);

    public bool Supports(CardGame game) => Categories.ContainsKey(game);

    public async Task<int> RefreshAsync(CardGame game, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (!Categories.TryGetValue(game, out var categoryId))
            throw new ArgumentException($"{game} has no sealed product source.", nameof(game));

        var client = httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OmniCard/1.0");

        progress?.Report("Fetching sealed product sets…");
        var groups = await TcgCsvCatalogClient.FetchGroupsAsync(client, categoryId, ct);
        var withProducts = await TcgCsvCatalogClient.FetchProductsAsync(client, categoryId, groups, logger,
            (done, total) => progress?.Report($"Sealed products: {done}/{total} sets"), ct);

        var setCodes = SetCodeMap(game);
        var rows = new List<SealedCatalogProduct>();
        foreach (var (group, products) in withProducts)
        {
            var setCode = SetCodeFor(group, setCodes);
            rows.AddRange(products.Where(IsSealed).Select(p => Map(p, game, group, setCode)));
        }
        rows = rows.GroupBy(r => r.ProductId).Select(g => g.Last()).ToList();

        // Prices only for the sets that have sealed products (most single-only promo sets have none).
        var groupsWithSealed = rows.Select(r => r.GroupId).ToHashSet();
        var priceGroups = groups.Where(g => groupsWithSealed.Contains(g.GroupId)).ToList();
        var prices = await TcgCsvCatalogClient.FetchPriceRowsAsync(client, categoryId, priceGroups, logger,
            (done, total) => progress?.Report($"Sealed prices: {done}/{total} sets"), ct);
        var now = DateTime.UtcNow;
        foreach (var row in rows)
            if (prices.TryGetValue(row.ProductId, out var productPrices))
                ApplyPrice(row, productPrices, now);

        progress?.Report($"Saving {rows.Count} sealed products…");
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Products.Where(p => p.Game == game).ExecuteDeleteAsync(ct);
        foreach (var chunk in rows.Chunk(1000))
        {
            db.Products.AddRange(chunk);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        await tx.CommitAsync(ct);

        logger.LogInformation("Sealed catalog refreshed: {Game} {Count} products", game, rows.Count);
        progress?.Report($"Sealed products updated ({rows.Count} products)");
        return rows.Count;
    }

    /// <summary>TCGplayer lists sealed products in the same sets as the cards; they are the products with
    /// neither a card number nor a rarity (puzzle inserts and code cards carry a rarity).</summary>
    internal static bool IsSealed(TcgCsvProduct p) =>
        TcgCsvCatalogClient.Extended(p, "Number") is null && TcgCsvCatalogClient.Extended(p, "Rarity") is null;

    internal static SealedCatalogProduct Map(TcgCsvProduct p, CardGame game, TcgCsvGroup group, string setCode) => new()
    {
        ProductId = p.ProductId,
        Game = game,
        GroupId = group.GroupId,
        SetCode = setCode,
        SetName = group.Name,
        Name = Clean(p.Name),
        CleanName = p.CleanName,
        Category = SealedCategoryGuesser.Guess(p.Name),
        Upc = NormalizeUpc(TcgCsvCatalogClient.Extended(p, "UPC")),
        ImageUrl = TcgCsvCatalogClient.ProductImage(p),
        Url = p.Url,
        ReleasedOn = p.PresaleInfo?.ReleasedOn,
    };

    /// <summary>The "Normal" subtype's prices (sealed products have one row), else the first priced row.</summary>
    internal static void ApplyPrice(SealedCatalogProduct row, List<TcgCsvPrice> prices, DateTime now)
    {
        var price = prices.FirstOrDefault(r => string.Equals(r.SubTypeName, "Normal", StringComparison.OrdinalIgnoreCase))
                    ?? prices.FirstOrDefault(r => r.MarketPrice is not null)
                    ?? prices.FirstOrDefault();
        if (price is null) return;
        row.MarketPrice = price.MarketPrice;
        row.LowPrice = price.LowPrice;
        row.PriceUpdatedAt = now;
    }

    // TCGplayer names now and then carry a stray non-breaking or replacement character.
    private static string Clean(string name) =>
        string.Join(' ', name.Replace(' ', ' ').Replace('�', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Digits only; null when there are none.</summary>
    public static string? NormalizeUpc(string? upc)
    {
        if (string.IsNullOrWhiteSpace(upc)) return null;
        var digits = new string(upc.Where(char.IsAsciiDigit).ToArray());
        return digits.Length == 0 ? null : digits;
    }

    /// <summary>A barcode without its leading zeros, so a 12-digit UPC-A and its 13-digit EAN form compare
    /// equal.</summary>
    public static string UpcKey(string upc) => NormalizeUpc(upc)?.TrimStart('0') ?? "";

    private sealed record SetCodes(Dictionary<string, string> ByName, Dictionary<string, string> ByCode);

    private SetCodes SetCodeMap(CardGame game)
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var byCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_games.TryGetValue(game, out var service))
        {
            try
            {
                foreach (var set in service.GetAvailableSets())
                {
                    if (string.IsNullOrWhiteSpace(set.SetCode)) continue;
                    byName.TryAdd(set.SetName.Trim(), set.SetCode);
                    byCode.TryAdd(set.SetCode.Trim(), set.SetCode);
                }
            }
            catch (Exception ex)
            {
                // No catalog yet (or it can't be read): fall back to TCGplayer's abbreviations.
                logger.LogDebug(ex, "No {Game} set list for sealed set codes", game);
            }
        }
        return new SetCodes(byName, byCode);
    }

    private static string SetCodeFor(TcgCsvGroup group, SetCodes codes)
    {
        if (codes.ByName.TryGetValue(group.Name.Trim(), out var byName)) return byName;
        var abbreviation = group.Abbreviation?.Trim() ?? "";
        if (abbreviation.Length > 0 && codes.ByCode.TryGetValue(abbreviation, out var byCode)) return byCode;
        return abbreviation;
    }

    public IReadOnlyList<SealedCatalogProduct> Search(CardGame? game, string query, int take = 25)
    {
        take = Math.Clamp(take, 1, 100);
        using var db = dbFactory.CreateDbContext();
        var q = db.Products.AsNoTracking().AsQueryable();
        if (game is { } g)
            q = q.Where(p => p.Game == g);

        var upc = UpcKey(query);
        if (upc.Length >= 8 && query.Trim().All(c => char.IsAsciiDigit(c) || c is ' ' or '-'))
            return FindByUpc(query).Where(p => game is null || p.Game == game).Take(take).ToList();

        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pattern = $"%{EscapeLike(word)}%";
            q = q.Where(p => EF.Functions.Like(p.Name, pattern, "\\")
                || EF.Functions.Like(p.SetName, pattern, "\\")
                || EF.Functions.Like(p.SetCode, pattern, "\\"));
        }
        return q.OrderByDescending(p => p.ReleasedOn).ThenBy(p => p.Name).Take(take).ToList();
    }

    public IReadOnlyList<SealedCatalogProduct> All(CardGame game)
    {
        using var db = dbFactory.CreateDbContext();
        return db.Products.AsNoTracking().Where(p => p.Game == game).ToList();
    }

    public SealedCatalogProduct? Get(int productId)
    {
        using var db = dbFactory.CreateDbContext();
        return db.Products.AsNoTracking().FirstOrDefault(p => p.ProductId == productId);
    }

    public IReadOnlyDictionary<int, SealedCatalogProduct> GetMany(IEnumerable<int> productIds)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, SealedCatalogProduct>();
        using var db = dbFactory.CreateDbContext();
        var result = new Dictionary<int, SealedCatalogProduct>();
        foreach (var chunk in ids.Chunk(500))
        {
            var list = chunk.ToList();
            foreach (var p in db.Products.AsNoTracking().Where(p => list.Contains(p.ProductId)))
                result[p.ProductId] = p;
        }
        return result;
    }

    public IReadOnlyList<SealedCatalogProduct> FindByUpc(string upc)
    {
        var key = UpcKey(upc);
        if (key.Length == 0) return [];
        using var db = dbFactory.CreateDbContext();
        var pattern = "%" + key;
        return db.Products.AsNoTracking()
            .Where(p => p.Upc != null && EF.Functions.Like(p.Upc, pattern))
            .AsEnumerable()
            .Where(p => UpcKey(p.Upc!) == key)
            .OrderByDescending(p => p.ReleasedOn)
            .ToList();
    }

    public IReadOnlyDictionary<CardGame, int> Counts()
    {
        using var db = dbFactory.CreateDbContext();
        return db.Products.AsNoTracking().GroupBy(p => p.Game)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionary(x => x.Key, x => x.Count);
    }

    private static string EscapeLike(string s) =>
        s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");
}

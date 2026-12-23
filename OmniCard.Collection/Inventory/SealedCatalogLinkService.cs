using OmniCard.CardMatching.Sealed;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

/// <summary>A catalog product suggested for one of the store's unlinked sealed products.</summary>
public sealed record SealedLinkSuggestion(int ProductId, SealedCatalogProduct Candidate, double Score, bool ByUpc);

/// <summary>
/// Links the store's sealed <see cref="Product"/>s to the sealed catalog (<see cref="ISealedCatalogService"/>)
/// and keeps linked products' market prices in step with it. A linked product's
/// <see cref="Product.LastMarketPrice"/> belongs to the catalog: it is rewritten after every sealed refresh,
/// and the Inventory page shows it read-only.
/// </summary>
public sealed partial class SealedCatalogLinkService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ISealedCatalogService catalog)
{
    /// <summary>Suggestions below this score are not offered.</summary>
    public const double MinScore = 0.5;

    /// <summary>Links (or with null unlinks) a product. Linking takes the catalog's price and picture, and
    /// fills the set name, set code and UPC when the product has none; the name and category stay the
    /// user's. Returns null when the product doesn't exist or is a single; throws
    /// <see cref="KeyNotFoundException"/> for an unknown catalog product.</summary>
    public Product? Link(int productId, int? tcgplayerProductId)
    {
        using var db = dbFactory.CreateDbContext();
        var product = db.Products.FirstOrDefault(p => p.Id == productId);
        if (product is null || product.Category == ProductCategory.Single)
            return null;

        if (tcgplayerProductId is not int id)
        {
            product.TcgplayerProductId = null;
            db.SaveChanges();
            return product;
        }

        var source = catalog.Get(id) ?? throw new KeyNotFoundException($"Catalog product {id} not found.");
        if (product.TcgplayerProductId != id && FindDuplicate(id, null, productId) is { } other)
            throw new DuplicateProductException(other, byBarcode: false);
        Apply(product, source, fillBlanks: true);
        db.SaveChanges();
        return product;
    }

    /// <summary>Another sealed product (not <paramref name="exceptProductId"/>) that is already the same item:
    /// linked to <paramref name="tcgplayerProductId"/>, or carrying <paramref name="upc"/> (leading zeros
    /// ignored). One store product per item keeps stock, prices and sales in one place. Null when none.</summary>
    public Product? FindDuplicate(int? tcgplayerProductId, string? upc, int? exceptProductId = null)
    {
        using var db = dbFactory.CreateDbContext();
        var sealedProducts = db.Products.AsNoTracking()
            .Where(p => p.Category != ProductCategory.Single && (exceptProductId == null || p.Id != exceptProductId));
        if (tcgplayerProductId is int id && sealedProducts.FirstOrDefault(p => p.TcgplayerProductId == id) is { } linked)
            return linked;
        var key = string.IsNullOrWhiteSpace(upc) ? "" : SealedCatalogService.UpcKey(upc);
        if (key.Length == 0) return null;
        return sealedProducts.Where(p => p.Upc != null && p.Upc != "").AsEnumerable()
            .FirstOrDefault(p => SealedCatalogService.UpcKey(p.Upc!) == key);
    }

    /// <summary>Copies a catalog product onto a store product: the link, price and picture always; the set
    /// details and UPC only into blank fields when <paramref name="fillBlanks"/>.</summary>
    public static void Apply(Product product, SealedCatalogProduct source, bool fillBlanks)
    {
        product.TcgplayerProductId = source.ProductId;
        if (source.MarketPrice is not null)
        {
            product.LastMarketPrice = source.MarketPrice;
            product.PriceUpdatedAt = source.PriceUpdatedAt ?? DateTime.UtcNow;
        }
        if (source.ImageUrl is not null)
            product.ImageUri = source.ImageUrl;
        if (!fillBlanks) return;
        if (string.IsNullOrWhiteSpace(product.SetName)) product.SetName = source.SetName;
        if (string.IsNullOrWhiteSpace(product.SetCode)) product.SetCode = source.SetCode;
        if (string.IsNullOrWhiteSpace(product.Upc)) product.Upc = source.Upc;
    }

    /// <summary>Writes the catalog's current market price (and picture) onto every linked product of
    /// <paramref name="game"/> (every game when null). A product whose catalog row has no price keeps its
    /// last one. Returns how many products changed.</summary>
    public int ApplyCatalogPrices(CardGame? game = null)
    {
        using var db = dbFactory.CreateDbContext();
        var linked = db.Products
            .Where(p => p.TcgplayerProductId != null && p.Category != ProductCategory.Single)
            .Where(p => game == null || p.Game == game)
            .ToList();
        if (linked.Count == 0) return 0;

        var rows = catalog.GetMany(linked.Select(p => p.TcgplayerProductId!.Value));
        var changed = 0;
        foreach (var product in linked)
        {
            if (!rows.TryGetValue(product.TcgplayerProductId!.Value, out var row) || row.MarketPrice is null)
                continue;
            if (product.LastMarketPrice == row.MarketPrice && product.ImageUri == (row.ImageUrl ?? product.ImageUri))
                continue;
            Apply(product, row, fillBlanks: false);
            changed++;
        }
        db.SaveChanges();
        return changed;
    }

    /// <summary>For each unlinked sealed product of <paramref name="game"/> (every game when null; only
    /// <paramref name="productIds"/> when given), the catalog product it most likely is: an exact UPC
    /// match, else the closest name (word overlap, a matching set code counts extra). Products with no
    /// candidate scoring at least <see cref="MinScore"/> are left out.</summary>
    public IReadOnlyList<SealedLinkSuggestion> Suggest(CardGame? game, IReadOnlyCollection<int>? productIds = null)
    {
        List<Product> unlinked;
        using (var db = dbFactory.CreateDbContext())
        {
            unlinked = db.Products.AsNoTracking()
                .Where(p => p.TcgplayerProductId == null && p.Category != ProductCategory.Single)
                .Where(p => game == null || p.Game == game)
                .ToList();
        }
        if (productIds is not null)
            unlinked = unlinked.Where(p => productIds.Contains(p.Id)).ToList();

        HashSet<int> taken;
        using (var db = dbFactory.CreateDbContext())
            taken = db.Products.AsNoTracking().Where(p => p.TcgplayerProductId != null)
                .Select(p => p.TcgplayerProductId!.Value).ToHashSet();

        var result = new List<SealedLinkSuggestion>();
        var pools = new Dictionary<CardGame, List<(SealedCatalogProduct Row, HashSet<string> Words)>>();
        foreach (var product in unlinked)
        {
            // The sealed catalog is per game: a general retail product (no game) has nothing to link to.
            if (product.Game is not { } productGame) continue;
            if (!string.IsNullOrWhiteSpace(product.Upc)
                && catalog.FindByUpc(product.Upc).FirstOrDefault(c => c.Game == productGame && !taken.Contains(c.ProductId)) is { } byUpc)
            {
                result.Add(new SealedLinkSuggestion(product.Id, byUpc, 1.0, ByUpc: true));
                continue;
            }

            if (!pools.TryGetValue(productGame, out var pool))
                pools[productGame] = pool = catalog.All(productGame)
                    .Where(r => !taken.Contains(r.ProductId))   // already some product's: linking would duplicate it
                    .Select(r => (r, Words(r.Name))).ToList();

            var words = Words(product.Name);
            if (words.Count == 0) continue;
            SealedCatalogProduct? best = null;
            var bestScore = 0.0;
            foreach (var (row, rowWords) in pool)
            {
                var score = Similarity(words, rowWords);
                if (!string.IsNullOrWhiteSpace(product.SetCode)
                    && string.Equals(product.SetCode.Trim(), row.SetCode, StringComparison.OrdinalIgnoreCase))
                    score += 0.15;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = row;
                }
            }
            if (best is not null && bestScore >= MinScore)
                result.Add(new SealedLinkSuggestion(product.Id, best, Math.Min(1.0, bestScore), ByUpc: false));
        }
        return result;
    }

    /// <summary>Overlap of two word sets (Dice coefficient): 1 for the same words, 0 for none shared.</summary>
    public static double Similarity(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var shared = a.Count(b.Contains);
        return 2.0 * shared / (a.Count + b.Count);
    }

    /// <summary>The meaningful lower-case words of a product name: punctuation dropped, "&amp;" and filler
    /// ("the", "of", "a", "and", "-") ignored, and the game name TCGplayer puts in front
    /// ("Disney Lorcana:", "Magic: The Gathering") dropped.</summary>
    public static HashSet<string> Words(string? name)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(name)) return words;
        foreach (Match m in Word().Matches(name.ToLowerInvariant()))
        {
            var w = m.Value;
            if (Filler.Contains(w)) continue;
            words.Add(w);
        }
        return words;
    }

    private static readonly HashSet<string> Filler =
        ["the", "of", "a", "an", "and", "disney", "lorcana", "magic", "gathering", "mtg", "pokemon", "pokémon", "tcg"];

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}

/// <summary>The item is already a product in the inventory (same catalog product or barcode): add lots to that
/// product instead of making a second one.</summary>
public sealed class DuplicateProductException(Product existing, bool byBarcode) : InvalidOperationException(
    byBarcode
        ? $"\"{existing.Name}\" already has this barcode. Add a lot to it instead of making a second product."
        : $"\"{existing.Name}\" is already linked to this catalog product. Add a lot to it instead of making a second product.")
{
    public Product Existing { get; } = existing;
}

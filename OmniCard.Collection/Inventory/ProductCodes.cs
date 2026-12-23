using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

/// <summary>Which of a product's codes a scan or typed code matched.</summary>
public enum ProductCodeKind { Barcode, AlternateBarcode, Sku }

/// <summary>A product a code names, and how.</summary>
public sealed record ProductCodeMatch(Product Product, ProductCodeKind Kind);

/// <summary>A code (barcode or SKU) that another product already carries.</summary>
public sealed record ProductCodeClash(Product Existing, ProductCodeKind Kind, string Code);

/// <summary>
/// Finds store products (never singles) by a scanned or typed code: the main barcode (<see cref="Product.Upc"/>), one
/// of its other barcodes (<see cref="ProductBarcode"/>) or its <see cref="Product.Sku"/>. Barcodes compare without
/// leading zeros (<see cref="Barcodes.Key"/>), so UPC-A and EAN-13 forms of a code find the same product; a SKU
/// compares whole, case ignored. Every barcode lookup goes through here so the counter, intake and duplicate
/// checks agree.
/// </summary>
public static class ProductCodes
{
    /// <summary>The products <paramref name="code"/> names, best first (main barcode, other barcode, SKU), each
    /// once. Empty for a blank code.</summary>
    public static List<ProductCodeMatch> Find(OmniCardDbContext ctx, string? code, int? exceptProductId = null)
    {
        var result = new List<ProductCodeMatch>();
        if (string.IsNullOrWhiteSpace(code)) return result;
        var text = code.Trim();
        var key = KeyOf(text);
        if (key.Length == 0) return result;
        var products = Others(ctx, exceptProductId);

        result.AddRange(ByMainBarcode(products, text).Select(p => new ProductCodeMatch(p, ProductCodeKind.Barcode)));
        var alternateIds = ctx.ProductBarcodes.AsNoTracking().Where(b => b.Key == key).Select(b => b.ProductId).ToList();
        if (alternateIds.Count > 0)
            result.AddRange(products.Where(p => alternateIds.Contains(p.Id)).OrderBy(p => p.Id).AsEnumerable()
                .Select(p => new ProductCodeMatch(p, ProductCodeKind.AlternateBarcode)));

        // A SKU may be all digits too ("10045"), so it's always looked up. Text columns compare case-insensitively
        // on both providers (SqliteParity).
        if (text.Length <= Product.MaxSkuLength)
            result.AddRange(products.Where(p => p.Sku == text).OrderBy(p => p.Id).AsEnumerable()
                .Select(p => new ProductCodeMatch(p, ProductCodeKind.Sku)));

        return result.DistinctBy(m => m.Product.Id).ToList();
    }

    private static IQueryable<Product> Others(OmniCardDbContext ctx, int? exceptProductId) =>
        ctx.Products.AsNoTracking()
            .Where(p => p.Category != ProductCategory.Single && (exceptProductId == null || p.Id != exceptProductId));

    /// <summary>Products whose main barcode is <paramref name="text"/>. A stored barcode may carry leading zeros the
    /// scan lacks (or the other way round): numeric codes narrow in SQL by their ending, then compare keys.</summary>
    private static List<Product> ByMainBarcode(IQueryable<Product> products, string text)
    {
        var key = KeyOf(text);
        var narrowed = Barcodes.IsNumeric(text, minDigits: 1)
            ? products.Where(p => p.Upc != null && EF.Functions.Like(p.Upc, "%" + key))
            : products.Where(p => p.Upc == text);
        return narrowed.OrderBy(p => p.Id).AsEnumerable().Where(p => p.Upc is not null && KeyOf(p.Upc) == key).ToList();
    }

    /// <summary>Ids of the products <paramref name="code"/> names (see <see cref="Find"/>).</summary>
    public static List<int> FindIds(OmniCardDbContext ctx, string? code) =>
        Find(ctx, code).Select(m => m.Product.Id).ToList();

    /// <summary>
    /// The first code of a product being saved that another product (not <paramref name="exceptProductId"/>)
    /// already carries: a barcode (main or other, either side) or the SKU. Null when every code is free. One
    /// product per barcode keeps a scan unambiguous.
    /// </summary>
    public static ProductCodeClash? FindClash(OmniCardDbContext ctx, IEnumerable<string?> barcodes, string? sku,
        int? exceptProductId)
    {
        var others = Others(ctx, exceptProductId);
        foreach (var barcode in barcodes)
        {
            if (string.IsNullOrWhiteSpace(barcode)) continue;
            var text = barcode.Trim();
            var key = KeyOf(text);
            if (key.Length == 0) continue;
            if (ByMainBarcode(others, text).FirstOrDefault() is { } byMain)
                return new ProductCodeClash(byMain, ProductCodeKind.Barcode, text);
            var otherId = ctx.ProductBarcodes.AsNoTracking()
                .Where(b => b.Key == key && (exceptProductId == null || b.ProductId != exceptProductId))
                .Select(b => (int?)b.ProductId).FirstOrDefault();
            if (otherId is int id && others.FirstOrDefault(p => p.Id == id) is { } byAlternate)
                return new ProductCodeClash(byAlternate, ProductCodeKind.AlternateBarcode, text);
        }

        var trimmedSku = string.IsNullOrWhiteSpace(sku) ? null : sku.Trim();
        if (trimmedSku is not null && others.FirstOrDefault(p => p.Sku == trimmedSku) is { } bySku)
            return new ProductCodeClash(bySku, ProductCodeKind.Sku, trimmedSku);
        return null;
    }

    /// <summary>A product's other barcodes, cleaned (<see cref="Barcodes.Clean"/>), without blanks, repeats or the
    /// main barcode itself.</summary>
    public static List<string> CleanAlternates(IEnumerable<string?>? alternates, string? mainBarcode)
    {
        var mainKey = string.IsNullOrWhiteSpace(mainBarcode) ? "" : KeyOf(mainBarcode);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var raw in alternates ?? [])
        {
            if (Barcodes.Clean(raw) is not { } code) continue;
            var key = KeyOf(code);
            if (key.Length == 0 || (mainKey.Length > 0 && key == mainKey) || !seen.Add(key)) continue;
            result.Add(code);
        }
        return result;
    }

    /// <summary>What two codes are compared by (and <see cref="ProductBarcode.Key"/>): a numeric barcode as its digits
    /// without leading zeros; any other code (letters) whole, trimmed and upper-cased.</summary>
    public static string KeyOf(string code) =>
        Barcodes.IsNumeric(code, minDigits: 1) ? Barcodes.Key(code) : code.Trim().ToUpperInvariant();

    /// <summary>Replaces a product's other barcodes with <paramref name="codes"/> (already cleaned).</summary>
    public static void ReplaceAlternates(OmniCardDbContext ctx, int productId, IReadOnlyList<string> codes)
    {
        var existing = ctx.ProductBarcodes.Where(b => b.ProductId == productId).ToList();
        var wanted = codes.ToDictionary(KeyOf, c => c);
        ctx.ProductBarcodes.RemoveRange(existing.Where(b => !wanted.ContainsKey(b.Key)));
        var kept = existing.Select(b => b.Key).ToHashSet();
        foreach (var (key, code) in wanted)
            if (!kept.Contains(key))
                ctx.ProductBarcodes.Add(new ProductBarcode { ProductId = productId, Code = code, Key = key });
    }

    /// <summary>Other barcodes of each of <paramref name="productIds"/>, oldest first.</summary>
    public static Dictionary<int, List<string>> AlternatesOf(OmniCardDbContext ctx, IReadOnlyCollection<int> productIds)
    {
        if (productIds.Count == 0) return [];
        var ids = productIds.Distinct().ToList();
        return ctx.ProductBarcodes.AsNoTracking().Where(b => ids.Contains(b.ProductId))
            .OrderBy(b => b.Id)
            .AsEnumerable()
            .GroupBy(b => b.ProductId)
            .ToDictionary(g => g.Key, g => g.Select(b => b.Code).ToList());
    }
}

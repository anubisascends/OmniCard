using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;

namespace OmniCard.Tests.Services.Inventory;

/// <summary>Barcode normalization (UPC-A, EAN-13 and typed digits compare equal) and <see cref="ProductCodes"/>: one
/// lookup by main barcode, other barcodes and SKU for every store product, never singles.</summary>
public class ProductCodesTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;

    public ProductCodesTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _conn.Dispose();

    [Theory]
    [InlineData("012345678905", "12345678905")]   // UPC-A
    [InlineData("0012345678905", "12345678905")]  // the same code as EAN-13
    [InlineData("0 12345-67890 5", "12345678905")] // typed with spaces and dashes
    [InlineData("", "")]
    public void Key_DropsLeadingZerosAndSeparators(string code, string key) => Assert.Equal(key, Barcodes.Key(code));

    [Theory]
    [InlineData("012345678905", true)]
    [InlineData("0012345678905", true)]
    [InlineData("4006381333931", true)]
    [InlineData("96385074", true)]   // EAN-8
    [InlineData("012345678904", false)]
    [InlineData("12345", false)]
    [InlineData("ABC123456789", false)]
    public void CheckDigit(string code, bool valid) => Assert.Equal(valid, Barcodes.HasValidCheckDigit(code));

    [Fact]
    public void Clean_KeepsDigitsOfANumericCode_AndTrimsASku()
    {
        Assert.Equal("012345678905", Barcodes.Clean(" 0123-4567-8905 "));
        Assert.Equal("SLV-100", Barcodes.Clean("  SLV-100 "));
        Assert.Null(Barcodes.Clean("  "));
        Assert.True(Barcodes.IsNumeric("0123 4567"));
        Assert.False(Barcodes.IsNumeric("12345"));
        Assert.False(Barcodes.IsNumeric("SLV-100"));
    }

    [Theory]
    [InlineData("0012345678905", "12345678905")]
    [InlineData(" slv-black ", "SLV-BLACK")]
    public void KeyOf_NumericAsBarcodeKey_LettersUpperCased(string code, string key) =>
        Assert.Equal(key, ProductCodes.KeyOf(code));

    [Fact]
    public void Find_ByMainBarcode_InEitherForm()
    {
        var sleeves = Seed("Matte sleeves", upc: "012345678905");

        using var ctx = new OmniCardDbContext(_opts);
        var match = Assert.Single(ProductCodes.Find(ctx, "0012345678905"));
        Assert.Equal(sleeves, match.Product.Id);
        Assert.Equal(ProductCodeKind.Barcode, match.Kind);
        Assert.Equal(sleeves, Assert.Single(ProductCodes.Find(ctx, "12345678905")).Product.Id);
        // A code ending the same way is a different code.
        Assert.Empty(ProductCodes.Find(ctx, "2345678905"));
        Assert.Empty(ProductCodes.Find(ctx, "  "));
    }

    [Fact]
    public void Find_ByOtherBarcode_AndBySku_CaseIgnored()
    {
        var dice = Seed("Dice set", upc: "4006381333931", sku: "DICE-RED");
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ProductCodes.ReplaceAlternates(ctx, dice, ProductCodes.CleanAlternates(["0 96385074", "96385074", "4006381333931"], "4006381333931"));
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(_opts);
        Assert.Equal(["096385074"], ProductCodes.AlternatesOf(read, [dice])[dice]); // the first form, once
        var byAlternate = Assert.Single(ProductCodes.Find(read, "096385074"));
        Assert.Equal((dice, ProductCodeKind.AlternateBarcode), (byAlternate.Product.Id, byAlternate.Kind));
        var bySku = Assert.Single(ProductCodes.Find(read, "dice-red"));
        Assert.Equal((dice, ProductCodeKind.Sku), (bySku.Product.Id, bySku.Kind));
    }

    [Fact]
    public void Find_NeverSingles_AndLetterCodesMatchWhole()
    {
        Seed("A single", upc: "012345678905", category: ProductCategory.Single, game: CardGame.Mtg);
        var box = Seed("Box", upc: "ABC123");

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Empty(ProductCodes.Find(ctx, "012345678905"));
        Assert.Equal(box, Assert.Single(ProductCodes.Find(ctx, "abc123")).Product.Id);
        Assert.Empty(ProductCodes.Find(ctx, "123"));
    }

    [Fact]
    public void FindClash_SeesMainAndOtherBarcodesAndSkus_ButNotTheProductItself()
    {
        var a = Seed("A", upc: "012345678905", sku: "A-1");
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ProductCodes.ReplaceAlternates(ctx, a, ["96385074"]);
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(_opts);
        Assert.Equal(ProductCodeKind.Barcode, ProductCodes.FindClash(read, ["0012345678905"], null, null)!.Kind);
        Assert.Equal(ProductCodeKind.AlternateBarcode, ProductCodes.FindClash(read, ["096385074"], null, null)!.Kind);
        Assert.Equal(ProductCodeKind.Sku, ProductCodes.FindClash(read, [], "a-1", null)!.Kind);
        Assert.Null(ProductCodes.FindClash(read, ["012345678905", "96385074"], "A-1", a));
        Assert.Null(ProductCodes.FindClash(read, ["4006381333931"], "B-1", null));
    }

    [Fact]
    public void ReplaceAlternates_KeepsUnchangedOnes_AndDropsTheRest()
    {
        var a = Seed("A");
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ProductCodes.ReplaceAlternates(ctx, a, ["111111", "222222"]);
            ctx.SaveChanges();
        }
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ProductCodes.ReplaceAlternates(ctx, a, ["222222", "333333"]);
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(_opts);
        Assert.Equal(["222222", "333333"], ProductCodes.AlternatesOf(read, [a])[a]);
    }

    private int Seed(string name, string? upc = null, string? sku = null,
        ProductCategory category = ProductCategory.Other, CardGame? game = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var p = new Product
        {
            Name = name, Upc = upc, Sku = sku, Category = category, Game = game,
            RetailCategory = game is null ? RetailCategory.Supplies : RetailCategory.SealedTcg,
        };
        ctx.Products.Add(p);
        ctx.SaveChanges();
        return p.Id;
    }
}

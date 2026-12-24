using OmniCard.Collection;
using OmniCard.CardMatching.Search;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Web.BuyLists;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;
using OmniCard.eBay;

namespace OmniCard.Tests.Web.Slabs;

/// <summary>Slabs among the owned cards: search, stacking, grouping, bulk pricing and their eBay condition.</summary>
public sealed class SlabCollectionTests : IDisposable
{
    private readonly BuyListFixture _f = new();

    public SlabCollectionTests()
    {
        var product = Product("raw", foil: false);
        Lot(product, 3);
        _f.Options.Slab(Lot(product), "11111111", "10");
        _f.Options.Slab(Lot(product), "22222222", "10");
        _f.Options.Slab(Lot(product), "33333333", "8.5");
        _f.Options.Slab(Lot(product), "A4444", "9.5", GradingCompany.Bgs);
        _f.Options.Slab(Lot(product), "55555555", "Authentic");
    }

    public void Dispose() => _f.Dispose();

    private int Product(string id, bool foil)
    {
        using var ctx = _f.Factory.CreateDbContext();
        var p = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, GameCardId = id, Name = "Card", SetCode = "dom", CollectorNumber = "1", Foil = foil };
        ctx.Products.Add(p);
        ctx.SaveChanges();
        return p.Id;
    }

    private int Lot(int productId, int quantity = 1)
    {
        using var ctx = _f.Factory.CreateDbContext();
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, Condition = "NM" };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private List<CollectionCard> Cards(string q = "")
    {
        using var ctx = _f.Factory.CreateDbContext();
        return CollectionQueryBuilder.BuildFilteredQuery(ctx, q, CardGame.Mtg, null, null).ToList();
    }

    private static string Certs(IEnumerable<CollectionCard> cards) => string.Join(",", cards.Select(c => c.CertNumber ?? "raw").Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("is:graded", "11111111,22222222,33333333,55555555,A4444")]
    [InlineData("is:slab", "11111111,22222222,33333333,55555555,A4444")]
    [InlineData("not:graded", "raw")]
    [InlineData("-is:graded", "raw")]
    [InlineData("grader:psa", "11111111,22222222,33333333,55555555")]
    [InlineData("grader=BGS", "A4444")]
    [InlineData("grader:beckett", "A4444")]
    [InlineData("grader!=psa", "A4444,raw")]
    [InlineData("grade:10", "11111111,22222222")]
    [InlineData("grade>=9", "11111111,22222222,A4444")]
    [InlineData("grade<9", "33333333")]
    [InlineData("grade:authentic", "55555555")]
    [InlineData("cert:22222222", "22222222")]
    [InlineData("cert:a4444", "A4444")]
    [InlineData("grader:psa grade>=9", "11111111,22222222")]
    public void Search_Sql_And_InMemory_Agree(string q, string expected)
    {
        Assert.Equal(expected, Certs(Cards(q)));
        var filter = ScryfallQueryParser.ParseFilter(q)!;
        Assert.Equal(expected, Certs(Cards().Where(c => CollectionCardMatcher.Matches(c, filter))));
    }

    [Fact]
    public void StackDuplicates_NeverStacksSlabs()
    {
        using var ctx = _f.Factory.CreateDbContext();
        var (total, rows) = CollectionController.PageStacked(CollectionQueryBuilder.BuildFilteredQuery(ctx, "", CardGame.Mtg, null, null), 0, 100);
        Assert.Equal(6, total);
        Assert.Equal(3, rows.Single(c => !c.IsSlab()).Quantity);
        Assert.All(rows.Where(c => c.IsSlab()), c => Assert.Equal(1, c.Quantity));
    }

    [Fact]
    public void Grouping_ByGrade_PutsTheBestFirst_AndRawCardsLast()
    {
        var (_, rows) = CollectionGrouping.Page(Cards(), ["gradingCompany", "grade"], c => c.ToList(), collapsedByDefault: false,
            new HashSet<string>(), 0, 100);
        var groups = rows.Where(r => r.Group is not null).Select(r => (r.Group!.Level, r.Group.Label)).ToList();
        Assert.Equal([(0, "PSA"), (1, "10"), (1, "8.5"), (1, "Authentic"), (0, "BGS"), (1, "9.5")], groups.Take(6));
        Assert.Equal(0, groups[6].Level); // the raw cards
    }

    [Fact]
    public void ACheapCardsSlab_IsNotBulk()
    {
        var rules = new BulkRules([new BulkPricingRule { Game = CardGame.Mtg, Threshold = 1m, Price = 5m }]);
        Assert.Equal(0.005m, rules.UnitValue(CardGame.Mtg, false, null, 0.10m));
        Assert.Equal(0.10m, rules.UnitValue(CardGame.Mtg, false, null, 0.10m, graded: true));
        foreach (var card in Cards())
        {
            card.MarketPrice = 0.10m;
            card.ApplyBulk(rules);
            Assert.Equal(!card.IsSlab(), card.IsBulk);
        }
    }

    [Fact]
    public void Ebay_GetsTheGraderGradeAndCertificate()
    {
        var card = Cards("cert:A4444").Single();
        var (condition, descriptors) = EbayListingService.ConditionOf(card, "NM");
        Assert.Equal("LIKE_NEW", condition);
        Assert.Equal(["27501", "27502", "27503"], descriptors.Select(d => (string)d["name"]));
        Assert.Equal("A4444", descriptors[2]["additionalInfo"]);

        Assert.Equal("USED_VERY_GOOD", EbayListingService.ConditionOf(Cards("not:graded").Single(), "NM").Condition);
        Assert.NotNull(EbayListingService.EbayGradeId(Cards("grade:authentic").Single()));
        Assert.Null(EbayListingService.EbayGradeId(new SlabInfo { GradingCompany = GradingCompany.Psa, Grade = "3.7", GradeValue = 3.7 }));
    }
}

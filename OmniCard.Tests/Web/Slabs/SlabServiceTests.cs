using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Slabs;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Services.Slabs;
using OmniCard.Tests.Web.BuyLists;
using OmniCard.Web.Services.Slabs;

namespace OmniCard.Tests.Web.Slabs;

/// <summary>Saving slabs: verified details come from what PSA said, a certificate is in the collection once, and a slab
/// is always one copy.</summary>
public sealed class SlabServiceTests : IDisposable
{
    private readonly BuyListFixture _f = new();
    private readonly SlabTestData _data = new();
    private readonly FakeSlabProvider _psa = new();
    private readonly SlabVerificationService _verification;
    private readonly SlabService _slabs;
    private readonly int _case;

    public SlabServiceTests()
    {
        _verification = new SlabVerificationService(_f.Factory, [_psa], _data.Settings);
        _slabs = new SlabService(_f.Factory, _verification, _f.Commits, TagRuleServices.Create(_f.Factory));
        _case = _f.Box("Case");
    }

    public void Dispose()
    {
        _f.Dispose();
        _data.Dispose();
    }

    private AddSlabRequest Request(string? cert = "12345678", string? grade = "9", string company = "PSA", string? cardId = "printing-1") => new()
    {
        ContainerId = _case, Game = "Mtg", GameCardId = cardId, Name = "Sol Ring", SetCode = "c21", CollectorNumber = "263",
        Company = company, CertNumber = cert, Grade = grade, PurchasePrice = 55m,
    };

    private InventoryLot Lot(int id)
    {
        using var ctx = _f.Factory.CreateDbContext();
        return ctx.Lots.AsNoTracking().Include(l => l.Product).Single(l => l.Id == id);
    }

    private static int Code(Action action) => Assert.Throws<SlabException>(action).StatusCode;

    [Fact]
    public void Add_ByHand_SavesACopyWithWhatWasTyped()
    {
        var lot = Lot(_slabs.Add(Request()).LotId);
        Assert.Equal((GradingCompany.Psa, "12345678", "9"), lot.Label());
        Assert.Equal((1, 9d, _case, 55m), (lot.Quantity, lot.GradeValue, lot.LocationId, lot.UnitCost));
        Assert.Null(lot.SlabVerifiedAt);
        Assert.Equal(("Sol Ring", "printing-1"), (lot.Product.Name, lot.Product.GameCardId));
    }

    [Fact]
    public async Task Add_AVerifiedCertificate_SavesWhatPsaSaid_NotWhatTheBrowserSent()
    {
        _psa.Certs["12345678"] = new SlabVerificationResult
        {
            CertNumber = "12345678", Grade = "10", GradeDescription = "GEM MT 10", SpecId = 5, TotalPopulation = 121, PopulationHigher = 0,
            CardName = "SOL RING", VerifiedAt = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc),
        };
        await _verification.VerifyAsync(GradingCompany.Psa, "12345678", refresh: false, default);

        var lot = Lot(_slabs.Add(Request(grade: "1")).LotId);
        Assert.Equal(("10", "GEM MT 10", 5, 121, 0), (lot.Grade, lot.GradeDescription, lot.SlabSpecId, lot.TotalPopulation, lot.PopulationHigher));
        Assert.NotNull(lot.SlabVerifiedAt);
        Assert.Equal("SOL RING", SlabVerificationService.ReadResult(lot.SlabMetadataJson)!.CardName);
    }

    [Fact]
    public void Add_TheSameCertificateTwice_IsRefused_ButAnotherCompanysNumberIsnt()
    {
        _slabs.Add(Request());
        Assert.Equal(409, Code(() => _slabs.Add(Request("0012345678"))));
        _slabs.Add(Request(company: "CGC"));
        _slabs.Add(Request(cert: null));
        _slabs.Add(Request(cert: null)); // nothing to tell them apart by
        using var ctx = _f.Factory.CreateDbContext();
        Assert.Equal(4, ctx.Lots.Count());
        Assert.All(ctx.Lots, l => Assert.Equal(1, l.Quantity));
    }

    [Fact]
    public void Add_WithoutACatalogCard_KeepsEachSlabItsOwnCard()
    {
        var a = Lot(_slabs.Add(Request("11111111", cardId: null)).LotId);
        var b = Lot(_slabs.Add(Request("22222222", cardId: "")).LotId);
        Assert.Equal("slab:psa:11111111", a.Product.GameCardId);
        Assert.NotEqual(a.ProductId, b.ProductId);
    }

    [Theory]
    [InlineData("PSA", "12", "9", "Mtg", "Sol Ring")]        // not a certificate number
    [InlineData("PSA", "12345678", "", "Mtg", "Sol Ring")]   // no grade
    [InlineData("PSA", "12345678", "11", "Mtg", "Sol Ring")]
    [InlineData("Nobody", "12345678", "9", "Mtg", "Sol Ring")]
    [InlineData("PSA", "12345678", "9", "Checkers", "Sol Ring")]
    [InlineData("PSA", "12345678", "9", "Mtg", " ")]
    public void Add_SomethingMissing_IsRefused_AndSavesNothing(string company, string cert, string grade, string game, string name)
    {
        var request = Request(cert, grade, company);
        Assert.Equal(400, Code(() => _slabs.Add(request with { Game = game, Name = name })));
        using var ctx = _f.Factory.CreateDbContext();
        Assert.Empty(ctx.Lots);
    }

    // ── The Buy List and customers' requests ────────────────────────────────────────────────────

    private int StillWanted(int entryId)
    {
        using var ctx = _f.Factory.CreateDbContext();
        return ctx.BuyListEntries.Single(e => e.Id == entryId).WantedQuantity;
    }

    private int Wanted(bool includeSlabs) => _f.Service.Add(new BuyListEntryCreateRequest
    {
        Game = "Mtg", Name = "Sol Ring", GameCardId = "printing-1", WantedQuantity = 2, IncludeSlabs = includeSlabs,
    }, "admin").Id;

    [Fact]
    public void Add_CountsOffABuyListCardThatTakesSlabs_AndGoesToItsSetAside()
    {
        var entry = Wanted(includeSlabs: true);
        var aside = _f.Box("For the owner");
        _f.Settings.Value.SetAsideLocationIds[Shared.Cards.CardGame.Mtg] = aside;

        var added = _slabs.Add(Request() with { ApplyBuyList = true });

        Assert.Equal((1, 1), (added.BuyList!.MatchedCopies, added.BuyList.SetAsideCopies));
        Assert.Equal(aside, Lot(added.LotId).LocationId);
        Assert.Equal((GradingCompany.Psa, "12345678", "9"), Lot(added.LotId).Label());
        Assert.Equal(1, StillWanted(entry));
    }

    [Theory]
    [InlineData(false, true)]  // the card is wanted raw
    [InlineData(true, false)]  // not added from the Scan page
    public void Add_LeavesTheBuyListAlone_Otherwise(bool includeSlabs, bool apply)
    {
        var entry = Wanted(includeSlabs);
        var added = _slabs.Add(Request() with { ApplyBuyList = apply });
        Assert.Equal(0, added.BuyList?.MatchedCopies ?? 0);
        Assert.Equal(_case, Lot(added.LotId).LocationId);
        Assert.Equal(2, StillWanted(entry));
    }

    [Fact]
    public void BuyList_KeepsAGradedAndARawWishApart()
    {
        Assert.NotEqual(Wanted(includeSlabs: true), Wanted(includeSlabs: false));
        Assert.Equal(Wanted(includeSlabs: true), Wanted(includeSlabs: true));
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void IsBuyList_FindsOwnedSlabs_OnlyWhenTheyAreWanted(bool includeSlabs, int found)
    {
        Wanted(includeSlabs);
        _slabs.Add(Request());
        _f.Commits.Commit(_case, [BuyListFixture.Scan("Sol Ring")]);
        using var ctx = _f.Factory.CreateDbContext();
        Assert.Equal(found, OmniCard.Collection.CollectionQueryBuilder
            .BuildFilteredQuery(ctx, "is:buylist", Shared.Cards.CardGame.Mtg, null, null).Count());
    }

    [Fact]
    public void Add_IntoAnotherGamesLocation_IsRefused() =>
        Assert.ThrowsAny<LocationRuleException>(() =>
            _slabs.Add(Request() with { ContainerId = _f.Box("Pokémon", game: Shared.Cards.CardGame.Pokemon) }));

    [Fact]
    public void Set_MarksAnOwnedCopy_AndRemoveMakesItRawAgain()
    {
        var lot = _f.Commits.Commit(_case, [BuyListFixture.Scan("Sol Ring")])[0];
        _slabs.Set(lot, new SetSlabRequest { Company = "BGS", CertNumber = "0001234567", Grade = "9.5" });
        Assert.Equal((GradingCompany.Bgs, "0001234567", "9.5"), Lot(lot).Label());

        _slabs.Set(lot, new SetSlabRequest { Company = "BGS", CertNumber = "0001234567", Grade = "10" }); // its own number isn't taken
        Assert.Equal("10", Lot(lot).Grade);

        _slabs.Remove(lot);
        Assert.Equal((null, null, null), Lot(lot).Label());
        Assert.Null(Lot(lot).GradeValue);
        Assert.Equal(404, Code(() => _slabs.Set(9999, new SetSlabRequest { Company = "PSA", Grade = "9" })));
    }

    [Fact]
    public void Set_OnAStackOrWithATakenCertificate_IsRefused()
    {
        var stack = _f.Commits.Commit(_case, [BuyListFixture.Scan("Sol Ring", quantity: 2)])[0];
        Assert.Equal(409, Code(() => _slabs.Set(stack, new SetSlabRequest { Company = "PSA", Grade = "9" })));

        _slabs.Add(Request());
        var other = _f.Commits.Commit(_case, [BuyListFixture.Scan("Mana Crypt", "printing-2")])[0];
        Assert.Equal(409, Code(() => _slabs.Set(other, new SetSlabRequest { Company = "PSA", CertNumber = "12345678", Grade = "9" })));
    }
}

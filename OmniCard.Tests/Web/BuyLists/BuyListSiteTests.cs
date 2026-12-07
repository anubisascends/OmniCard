using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Sites;
using OmniCard.Web.Services;
using OmniCard.Web.Services.BuyList;

namespace OmniCard.Tests.Web.BuyLists;

/// <summary>
/// The global want list next to each site's own: a site's entry only flags, claims and counts copies in that
/// site; set-aside locations are per site and never send copies to another building; deleting a site hands
/// its list and set-aside locations to the site its locations move to.
/// </summary>
public class BuyListSiteTests : IDisposable
{
    private readonly BuyListFixture _f = new();
    private readonly int _shop;

    public BuyListSiteTests() => _shop = _f.Site("Shop");

    public void Dispose() => _f.Dispose();

    private static BuyListCandidate Card(string name, int? site, string id = "printing-1") =>
        new(CardGame.Mtg, name, id, false, 1, site);

    [Fact]
    public void A_Site_Entry_Applies_Only_There_And_A_Global_One_Everywhere()
    {
        _f.Want("Bolt", siteId: _shop);
        _f.Want("Shock", cardId: "printing-2");

        var result = _f.Service.Allocate(
        [
            Card("Bolt", _shop), Card("Bolt", Site.DefaultSiteId), Card("Bolt", null),
            Card("Shock", _shop, "printing-2"), Card("Shock", Site.DefaultSiteId, "printing-2"),
        ]);

        Assert.NotNull(result[0].Hit);
        Assert.Equal("Shop", result[0].Hit!.SiteName);
        Assert.Null(result[1].Hit);
        Assert.NotNull(result[2].Hit); // where it goes isn't known yet: every list flags
        Assert.Null(result[3].Hit!.SiteName);
        Assert.NotNull(result[4].Hit);
    }

    [Fact]
    public void The_Site_List_Is_Filled_Before_The_Global_One()
    {
        var global = _f.Want("Bolt", quantity: 1);
        var local = _f.Want("Bolt", quantity: 1, siteId: _shop);

        var result = _f.Service.Allocate([Card("Bolt", _shop)]);

        Assert.Equal([(local.Id, 1)], result[0].Takes);
        Assert.NotEqual(global.Id, local.Id); // the same card on two lists stays two entries
    }

    [Fact]
    public void Commit_Into_A_Site_Uses_Its_List_And_Its_Set_Aside_Location_Only()
    {
        var homeBin = _f.Box("Home bin");
        var homeSetAside = _f.Box("Home wants");
        var shopBin = _f.Box("Shop bin", siteId: _shop);
        var shopSetAside = _f.Box("Shop wants", siteId: _shop);
        _f.Service.SetSetAside(CardGame.Mtg, homeSetAside);
        _f.Want("Bolt", siteId: _shop);
        _f.Want("Shock", "printing-2");

        var atShop = _f.Commits.CommitWithBuyList(shopBin, [BuyListFixture.Scan("Bolt"), BuyListFixture.Scan("Shock", "printing-2")]);
        // No shop set-aside yet: the home one is never used for shop copies.
        Assert.Equal((2, 0), (atShop.BuyList!.MatchedCopies, atShop.BuyList.SetAsideCopies));

        _f.Want("Bolt", siteId: _shop);
        _f.Service.SetSetAside(CardGame.Mtg, shopSetAside);
        var again = _f.Commits.CommitWithBuyList(shopBin, [BuyListFixture.Scan("Bolt")]);
        Assert.Equal(["Shop wants"], again.BuyList!.SetAsideLocations);

        var atHome = _f.Commits.CommitWithBuyList(homeBin, [BuyListFixture.Scan("Bolt")]);
        Assert.Null(atHome.BuyList); // the shop's want doesn't reach home copies

        Assert.Equal(homeSetAside, _f.Service.SetAsideLocation(CardGame.Mtg, Site.DefaultSiteId)!.Value.Id);
        Assert.Equal(shopSetAside, _f.Service.SetAsideLocation(CardGame.Mtg, _shop)!.Value.Id);
    }

    [Fact]
    public void A_Legacy_Game_Wide_Set_Aside_Only_Serves_Its_Own_Site()
    {
        var home = _f.Box("Home wants");
        _f.Settings.Value.SetAsideLocationIds[CardGame.Mtg] = home;

        Assert.Equal(home, _f.Service.SetAsideLocation(CardGame.Mtg, Site.DefaultSiteId)!.Value.Id);
        Assert.Null(_f.Service.SetAsideLocation(CardGame.Mtg, _shop));

        // Choosing one for the shop leaves home's in place; clearing home's retires the old setting.
        _f.Service.SetSetAside(CardGame.Mtg, _f.Box("Shop wants", siteId: _shop));
        Assert.True(_f.Settings.Value.SetAsideLocationIds.ContainsKey(CardGame.Mtg));
        _f.Service.SetSetAside(CardGame.Mtg, null, Site.DefaultSiteId);
        Assert.Null(_f.Service.SetAsideLocation(CardGame.Mtg, Site.DefaultSiteId));
        Assert.NotNull(_f.Service.SetAsideLocation(CardGame.Mtg, _shop));
    }

    [Fact]
    public void List_Shows_The_Global_List_And_The_Picked_Sites_With_Per_Site_Owned_Counts()
    {
        _f.Commits.Commit(_f.Box("Home bin"), [BuyListFixture.Scan("Bolt", quantity: 2)]);
        _f.Commits.Commit(_f.Box("Shop bin", siteId: _shop), [BuyListFixture.Scan("Bolt", quantity: 3)]);
        _f.Want("Bolt", quantity: 9);
        _f.Want("Bolt", quantity: 9, siteId: _shop);
        var shed = _f.Site("Shed");
        _f.Want("Shock", "printing-2", siteId: shed);

        var all = _f.Service.List(CardGame.Mtg, false, null).Items;
        Assert.Equal(3, all.Count);
        Assert.Equal(5, all.Single(i => i.Name == "Bolt" && i.SiteId == null).OwnedCopies);
        Assert.Equal(3, all.Single(i => i.Name == "Bolt" && i.SiteId == _shop).OwnedCopies);
        Assert.Equal("Shop", all.Single(i => i.SiteId == _shop).SiteName);

        var shopOnly = _f.Service.List(CardGame.Mtg, false, null, [_shop], _shop).Items;
        Assert.Equal([null, _shop], shopOnly.Select(i => i.SiteId).Order().ToArray());

        // A user who can't read the shed doesn't see its list.
        var visible = _f.Service.List(CardGame.Mtg, false, [Site.DefaultSiteId, _shop]).Items;
        Assert.DoesNotContain(visible, i => i.SiteId == shed);
    }

    [Fact]
    public void Adding_The_Same_Card_Merges_Only_Within_One_List()
    {
        _f.Want("Bolt", quantity: 1);
        var shop = _f.Want("Bolt", quantity: 1, siteId: _shop);
        var merged = _f.Want("Bolt", quantity: 2, siteId: _shop);

        Assert.False(shop.Merged);
        Assert.True(merged.Merged);
        Assert.Equal(3, merged.WantedQuantity);
        Assert.Throws<BuyListException>(() => _f.Want("Bolt", siteId: 999));
    }

    [Fact]
    public void Update_Moves_An_Entry_Between_Lists()
    {
        var entry = _f.Want("Bolt");

        var moved = _f.Service.Update(entry.Id, new BuyListEntryUpdateRequest { SiteId = _shop, WantedQuantity = 1 })!;

        Assert.Equal(_shop, moved.SiteId);
        Assert.Equal("Shop", moved.SiteName);
    }

    [Fact]
    public void Is_Buylist_Search_Respects_The_Entry_Site()
    {
        _f.Commits.Commit(_f.Box("Home bin"), [BuyListFixture.Scan("Bolt")]);
        _f.Commits.Commit(_f.Box("Shop bin", siteId: _shop), [BuyListFixture.Scan("Bolt")]);
        _f.Want("Bolt", siteId: _shop);

        using var ctx = _f.Factory.CreateDbContext();
        var hits = CollectionQueryBuilder.BuildFilteredQuery(ctx, "is:buylist", CardGame.Mtg, null, null)
            .Select(c => c.Container!.Name).ToList();
        Assert.Equal(["Shop bin"], hits);
    }

    [Fact]
    public void Deleting_A_Site_Hands_Its_List_And_Set_Aside_To_The_Target()
    {
        var shopWants = _f.Box("Shop wants", siteId: _shop);
        _f.Service.SetSetAside(CardGame.Mtg, shopWants);
        _f.Want("Bolt", siteId: _shop);
        var sites = new SiteService(_f.Factory, new SiteAccessService(_f.Factory), _f.Settings);

        Assert.True(sites.Delete(_shop, Site.DefaultSiteId));

        using var ctx = _f.Factory.CreateDbContext();
        Assert.Equal(Site.DefaultSiteId, ctx.BuyListEntries.Single().SiteId);
        Assert.Equal(shopWants, _f.Service.SetAsideLocation(CardGame.Mtg, Site.DefaultSiteId)!.Value.Id);
    }
}

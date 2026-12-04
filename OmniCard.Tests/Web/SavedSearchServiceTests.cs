using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Views;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services.Search;

namespace OmniCard.Tests.Web;

/// <summary>
/// The query builder's kept searches: personal vs admin-shared, scoping by search box kind + game, replacing
/// by name, and the recent list (newest first, deduped, capped).
/// </summary>
public class SavedSearchServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly SteppingTime _time = new();
    private readonly SavedSearchService _searches;
    private readonly int _alice;
    private readonly int _bob;
    private readonly int _admin;

    public SavedSearchServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        _searches = new SavedSearchService(new TestDbContextFactory(_opts), _time);
        _alice = AddUser("alice");
        _bob = AddUser("bob");
        _admin = AddUser("boss", isAdmin: true);
    }

    public void Dispose() => _conn.Dispose();

    private int AddUser(string name, bool isAdmin = false)
    {
        using var db = new OmniCardDbContext(_opts);
        var u = new User { Username = name, PasswordHash = "x", IsAdmin = isAdmin };
        db.Users.Add(u);
        db.SaveChanges();
        return u.Id;
    }

    private SavedSearchDto Save(int user, string name, string query, string context = "collection", string? game = "Mtg",
        bool shared = false, bool isAdmin = false) =>
        _searches.Save(user, isAdmin, new SaveSearchRequest(name, query, context, game, shared));

    [Fact]
    public void List_ShowsOwnThenShared_NotOtherUsers()
    {
        Save(_alice, "Mine", "is:foil");
        Save(_bob, "Bob's", "tag:x");
        Save(_admin, "Everyone", "price>=10", shared: true, isAdmin: true);

        var list = _searches.List(_alice, false, "collection", "Mtg");
        Assert.Equal(["Mine", "Everyone"], list.Saved.Select(s => s.Name));
        Assert.True(list.Saved[0].CanEdit);
        Assert.False(list.Saved[1].CanEdit); // shared: admins only
        Assert.True(_searches.List(_admin, true, "collection", "Mtg").Saved.Single(s => s.Shared).CanEdit);
    }

    [Fact]
    public void List_IsScopedToBoxKindAndGame()
    {
        Save(_alice, "Collection MTG", "a");
        Save(_alice, "Listings MTG", "b", context: "listings");
        Save(_alice, "All games", "c", game: null);

        Assert.Equal(["Collection MTG"], _searches.List(_alice, false, "collection", "Mtg").Saved.Select(s => s.Name));
        Assert.Equal(["All games"], _searches.List(_alice, false, "collection", null).Saved.Select(s => s.Name));
        Assert.Equal("all", _searches.List(_alice, false, "collection", null).Saved[0].Game);
    }

    [Fact]
    public void Save_SameName_ReplacesTheQuery()
    {
        var first = Save(_alice, "Foils", "is:foil");
        var second = Save(_alice, "foils", "is:foil r>=rare");
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("is:foil r>=rare", _searches.List(_alice, false, "collection", "Mtg").Saved.Single().Query);
    }

    [Fact]
    public void Sharing_And_SharedEdits_AreAdminOnly()
    {
        var ex = Assert.Throws<SavedSearchException>(() => Save(_alice, "x", "y", shared: true));
        Assert.Equal(SavedSearchErrorKind.Forbidden, ex.Kind);

        var shared = Save(_admin, "Shared", "is:foil", shared: true, isAdmin: true);
        Assert.Equal(SavedSearchErrorKind.Forbidden,
            Assert.Throws<SavedSearchException>(() => _searches.Delete(shared.Id, _alice, false)).Kind);
        _searches.Delete(shared.Id, _admin, true);
        Assert.Empty(_searches.List(_alice, false, "collection", "Mtg").Saved);
    }

    [Fact]
    public void OtherUsersSearches_AreNotFound()
    {
        var mine = Save(_alice, "Mine", "is:foil");
        Assert.Equal(SavedSearchErrorKind.NotFound,
            Assert.Throws<SavedSearchException>(() => _searches.Update(mine.Id, _bob, false, new UpdateSavedSearchRequest("x", null))).Kind);
    }

    [Fact]
    public void Update_RenameOntoAnotherName_IsRefused()
    {
        Save(_alice, "A", "a");
        var b = Save(_alice, "B", "b");
        Assert.Equal(SavedSearchErrorKind.BadRequest,
            Assert.Throws<SavedSearchException>(() => _searches.Update(b.Id, _alice, false, new UpdateSavedSearchRequest("a", null))).Kind);
        var renamed = _searches.Update(b.Id, _alice, false, new UpdateSavedSearchRequest("C", "c"));
        Assert.Equal(("C", "c"), (renamed.Name, renamed.Query));
    }

    [Theory]
    [InlineData(null, "q", "collection", "Enter a name.")]
    [InlineData("n", " ", "collection", "There's no search to save.")]
    [InlineData("n", "q", "nonsense", "Unknown search box 'nonsense'.")]
    public void Save_RejectsBadInput(string? name, string query, string context, string message)
    {
        var ex = Assert.Throws<SavedSearchException>(() => _searches.Save(_alice, false, new SaveSearchRequest(name, query, context, "Mtg")));
        Assert.Equal(message, ex.Message);
    }

    [Fact]
    public void Recent_NewestFirst_MovesRepeatsToTop_KeepsTen()
    {
        void Use(string q) => _searches.RecordRecent(_alice, new RecentSearchRequest(q, "collection", "Mtg"));
        for (var i = 1; i <= 12; i++) Use($"q{i}");
        Use("q5");
        Use("  ");

        var recent = _searches.List(_alice, false, "collection", "Mtg").Recent.Select(r => r.Query).ToList();
        Assert.Equal(SavedSearch.RecentLimit, recent.Count);
        Assert.Equal(["q5", "q12", "q11", "q10", "q9", "q8", "q7", "q6", "q4", "q3"], recent);
        Assert.Empty(_searches.List(_bob, false, "collection", "Mtg").Recent);

        _searches.ClearRecent(_alice, "collection", "Mtg");
        Assert.Empty(_searches.List(_alice, false, "collection", "Mtg").Recent);
    }

    [Fact]
    public void DeletingAUser_TakesTheirSearches()
    {
        Save(_bob, "Bob's", "tag:x");
        _searches.RecordRecent(_bob, new RecentSearchRequest("x", "collection", "Mtg"));
        using (var db = new OmniCardDbContext(_opts))
        {
            db.Users.Remove(db.Users.Single(u => u.Id == _bob));
            db.SaveChanges();
        }
        using var check = new OmniCardDbContext(_opts);
        Assert.Empty(check.SavedSearches);
    }

    /// <summary>A clock that moves a second each read, so recent searches have distinct times.</summary>
    private sealed class SteppingTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now = _now.AddSeconds(1);
    }
}

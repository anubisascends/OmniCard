using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Collection.Sales.Ebay;
using OmniCard.Data;
using OmniCard.eBay;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Ebay;

namespace OmniCard.Tests.Web;

/// <summary>The web side of the eBay sync (issue #308): the webhook endpoint, topic choice, notification visibility, the
/// verification token, and the Listings grid's eBay tokens and sorts.</summary>
public sealed class EbaySyncWebTests : IDisposable
{
    private const string Endpoint = "https://shop.example.test/api/ebay/notifications";
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public EbaySyncWebTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _key.Dispose();
        _conn.Dispose();
    }

    // ── Webhook endpoint ──

    private sealed class MemorySettings : IEbaySyncSettingsService
    {
        public EbaySyncSettings Settings { get; } = new() { VerificationToken = EbaySyncSettingsService.NewToken() };
        public EbaySyncState State { get; } = new();
        public EbaySyncSettings Get() => Settings;
        public void Save(EbaySyncSettings settings) { }
        public EbaySyncState GetState() => State;
        public void UpdateState(Action<EbaySyncState> change) => change(State);
    }

    private sealed class RecordingTrigger : IEbaySyncTrigger
    {
        public List<(EbaySyncParts Parts, string? OrderId)> Nudges { get; } = [];
        public void Nudge(EbaySyncParts parts, string? orderId = null) => Nudges.Add((parts, orderId));
    }

    private sealed class KeyClient(EbayPublicKey key) : IEbayNotificationClient
    {
        public Task<EbayResult<EbayPublicKey>> GetPublicKeyAsync(string keyId, CancellationToken ct = default) =>
            Task.FromResult(EbayResult<EbayPublicKey>.Of(key));
        public Task<EbayResult<List<EbayTopic>>> GetTopicsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<string>> EnsureDestinationAsync(string endpoint, string verificationToken, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<Dictionary<string, (string SubscriptionId, string DestinationId, string Status)>>> GetSubscriptionsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<string>> SubscribeAsync(string topicId, string destinationId, string schemaVersion, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<bool>> EnableSubscriptionAsync(string subscriptionId, string topicId, string destinationId, string schemaVersion, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<bool>> TestSubscriptionAsync(string subscriptionId, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private (EbayNotificationsController Controller, MemorySettings Settings, RecordingTrigger Trigger) Webhook(
        byte[]? body = null, string? signature = null, bool configured = true)
    {
        var settings = new MemorySettings();
        if (configured) settings.Settings.NotificationEndpointUrl = Endpoint;
        var trigger = new RecordingTrigger();
        var verifier = new EbayNotificationVerifier(
            new KeyClient(new EbayPublicKey("ECDSA", "SHA1", _key.ExportSubjectPublicKeyInfoPem())), TimeProvider.System);
        var controller = new EbayNotificationsController(settings, verifier, trigger, new TestDbContextFactory(_opts),
            TimeProvider.System, NullLogger<EbayNotificationsController>.Instance);
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Body = new MemoryStream(body ?? []);
        if (signature is not null) http.Request.Headers["X-EBAY-SIGNATURE"] = signature;
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        return (controller, settings, trigger);
    }

    private string Sign(byte[] body) => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
    {
        alg = "ECDSA", kid = "k1", digest = "SHA1",
        signature = Convert.ToBase64String(_key.SignData(body, HashAlgorithmName.SHA1, DSASignatureFormat.Rfc3279DerSequence)),
    })));

    private static byte[] Notification(string topic, string id, string orderId) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
    {
        metadata = new { topic, schemaVersion = "1.0" },
        notification = new { notificationId = id, data = new { order = new { orderId } } },
    }));

    [Fact]
    public void Challenge_AnswersTheHashOfCodeTokenAndEndpoint()
    {
        var (controller, settings, _) = Webhook();
        var result = Assert.IsType<JsonResult>(controller.Challenge("abc123"));
        var json = JsonSerializer.Serialize(result.Value);
        Assert.Contains(EbayNotificationVerifier.ChallengeResponse("abc123", settings.Settings.VerificationToken!, Endpoint), json);
    }

    [Fact]
    public void Challenge_WithoutAnEndpoint_IsNotFound()
    {
        var (controller, _, _) = Webhook(configured: false);
        Assert.IsType<NotFoundResult>(controller.Challenge("abc"));
    }

    [Fact]
    public async Task Post_WithABadSignature_Is412_AndWakesNothing()
    {
        var body = Notification("ORDER_CONFIRMATION", "n1", "12-1");
        var (controller, _, trigger) = Webhook(body, signature: Sign("{}"u8.ToArray()));
        var result = Assert.IsType<StatusCodeResult>(await controller.Receive(CancellationToken.None));
        Assert.Equal(StatusCodes.Status412PreconditionFailed, result.StatusCode);
        Assert.Empty(trigger.Nudges);
    }

    [Fact]
    public async Task Post_WithoutASignature_Is412()
    {
        var (controller, _, _) = Webhook(Notification("ORDER_CONFIRMATION", "n1", "12-1"));
        var result = Assert.IsType<StatusCodeResult>(await controller.Receive(CancellationToken.None));
        Assert.Equal(StatusCodes.Status412PreconditionFailed, result.StatusCode);
    }

    [Fact]
    public async Task SignedPost_NudgesTheOrderSync_Once()
    {
        var body = Notification("ORDER_CONFIRMATION", "n-77", "12-34567-89012");
        var (first, settings, trigger) = Webhook(body, Sign(body));
        Assert.IsType<NoContentResult>(await first.Receive(CancellationToken.None));
        Assert.Equal((EbaySyncParts.Orders, "12-34567-89012"), Assert.Single(trigger.Nudges));
        Assert.NotNull(settings.State.LastWebhookAt);

        // eBay retries: the same notification is acknowledged but not acted on again.
        var (again, _, trigger2) = Webhook(body, Sign(body));
        Assert.IsType<NoContentResult>(await again.Receive(CancellationToken.None));
        Assert.Empty(trigger2.Nudges);
    }

    [Fact]
    public async Task Post_WithoutAnEndpoint_IsNotFound()
    {
        var body = Notification("ORDER_CONFIRMATION", "n1", "1");
        var (controller, _, _) = Webhook(body, Sign(body), configured: false);
        Assert.IsType<NotFoundResult>(await controller.Receive(CancellationToken.None));
    }

    // ── Topics ──

    private static EbayTopic Topic(string id, string status = "ENABLED", string? schema = "1.0", params string[] scopes) =>
        new(id, "USER", status, scopes, schema);

    [Fact]
    public void Picker_TakesWantedTopicsTheConnectionMayHear()
    {
        var granted = new[] { EbayScopes.Fulfillment };
        var (subscribe, skipped) = EbayTopicPicker.Pick(
        [
            Topic("ORDER_CONFIRMATION", scopes: EbayScopes.Fulfillment),
            Topic("WATCHLIST_REVISION", scopes: "https://api.ebay.com/oauth/api_scope/buy.watchlist.read"),
            Topic("ITEM_MARKED_SHIPPED", status: "DISABLED"),
            Topic("ORDER_RETURN_ACTIVITY", schema: null),
            Topic("MARKETPLACE_ACCOUNT_DELETION"),
        ], granted);

        Assert.Equal(["ORDER_CONFIRMATION"], subscribe.Select(t => t.TopicId));
        Assert.Contains("WATCHLIST_REVISION", skipped.Keys);
        Assert.Contains("ITEM_MARKED_SHIPPED", skipped.Keys);
        Assert.Contains("ORDER_RETURN_ACTIVITY", skipped.Keys);
        Assert.DoesNotContain("MARKETPLACE_ACCOUNT_DELETION", skipped.Keys);
    }

    [Theory]
    [InlineData("ORDER_CONFIRMATION", EbaySyncParts.Orders)]
    [InlineData("ORDER_RETURN_ACTIVITY", EbaySyncParts.Orders | EbaySyncParts.Finances)]
    [InlineData("WATCHLIST_REVISION", EbaySyncParts.Engagement)]
    [InlineData("LISTING", EbaySyncParts.Engagement)]
    [InlineData("SELLER_PAYOUT", EbaySyncParts.Finances)]
    [InlineData(null, EbaySyncParts.None)]
    public void PartsFor(string? topic, EbaySyncParts parts) => Assert.Equal(parts, EbayTopicPicker.PartsFor(topic));

    // ── Notifications ──

    [Fact]
    public void Notification_IsVisibleWithItsPermissionAndSite()
    {
        var n = new AppNotification { Kind = NotificationKinds.EbayOrderReceived, Permission = "sales.orders.view", SiteId = 2 };
        var orders = new HashSet<string> { "sales.orders.view" };
        Assert.True(NotificationService.Visible(n, orders, [1, 2]));
        Assert.False(NotificationService.Visible(n, new HashSet<string>(), [1, 2]));
        Assert.False(NotificationService.Visible(n, orders, [1]));
        Assert.True(NotificationService.Visible(n, null, null)); // no sign-in site / unrestricted
        Assert.True(NotificationService.Visible(new AppNotification { Kind = "x" }, new HashSet<string>(), [1]));
    }

    [Fact]
    public void Purge_DropsOnlyOldNotifications()
    {
        var now = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Notifications.Add(new AppNotification { Kind = "old", CreatedAt = now.AddDays(-NotificationService.KeepDays - 1) });
        ctx.Notifications.Add(new AppNotification { Kind = "new", CreatedAt = now.AddDays(-1) });
        ctx.SaveChanges();

        Assert.Equal(1, NotificationService.Purge(ctx, now));
        Assert.Equal("new", ctx.Notifications.AsNoTracking().Single().Kind);
    }

    // ── Settings ──

    [Fact]
    public void VerificationToken_IsMadeOnce_AndFollowsEbaysRule()
    {
        var dir = Directory.CreateTempSubdirectory("omnicard-ebay-sync-");
        try
        {
            var service = new EbaySyncSettingsService(new DataPath(dir.FullName));
            var token = service.Get().VerificationToken;
            Assert.True(EbaySyncSettingsService.IsValidToken(token));
            Assert.Equal(token, new EbaySyncSettingsService(new DataPath(dir.FullName)).Get().VerificationToken);

            service.UpdateState(s => s.Errors["orders"] = "boom");
            Assert.Equal("boom", service.GetState().Errors["orders"]);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("short", false)]
    [InlineData("abcdefghijklmnopqrstuvwxyz012345", true)]
    [InlineData("abcdefghijklmnopqrstuvwxyz01234!", false)]
    public void IsValidToken(string? token, bool valid) => Assert.Equal(valid, EbaySyncSettingsService.IsValidToken(token));

    private sealed class DataPath(string dir) : OmniCard.Shared.Settings.IDataPathService
    {
        public string DataDirectory => dir;
        public string ScansDirectory => dir;
        public string TempScansDirectory => dir;
        public string SymbolsCacheDirectory => dir;
        public string LogsDirectory => dir;
        public string TradesDirectory => dir;
        public string? PendingDataDirectory => null;
        public bool IsMigrationPending => false;
        public void SetPendingDataDirectory(string path) { }
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }

    // ── Listings grid ──

    private static ListingGridItem Item(int id, decimal listed, decimal market, int? watchers = null, int? views = null) =>
        new(new Listing { Id = id, LotId = id, Channel = SalesChannel.Ebay, Status = ListingStatus.Listed, ListedPrice = listed, Quantity = 1 },
            new CollectionCard { Id = id, Name = $"Card {id}", MarketPrice = market, Game = CardGame.Mtg },
            "item" + id, "Active",
            new ListingEngagement(watchers, views, null, null, null, false, null, null));

    [Fact]
    public void Query_TakesOutWatchersViewsAndDrift()
    {
        var (card, filter) = ListingGrid.ParseQuery("sol ring watchers:2 views>=10 drift:25 channel:ebay");

        Assert.Equal("sol ring", card);
        Assert.Equal(2, filter.MinWatchers);
        Assert.Equal(10, filter.MinViews);
        Assert.Equal(25m, filter.DriftPercent);
        Assert.Equal(["Ebay"], filter.Channels);
    }

    [Fact]
    public void EngagementTokens_FilterItems()
    {
        var (_, watchers) = ListingGrid.ParseQuery("watchers:3");
        Assert.True(watchers.Matches(Item(1, 5, 5, watchers: 3)));
        Assert.False(watchers.Matches(Item(2, 5, 5, watchers: 2)));
        Assert.False(watchers.Matches(Item(3, 5, 5)));

        var (_, drift) = ListingGrid.ParseQuery("drift:20");
        Assert.True(drift.Matches(Item(4, 13, 10)));  // 30 % above
        Assert.True(drift.Matches(Item(5, 7, 10)));   // 30 % below
        Assert.False(drift.Matches(Item(6, 11, 10))); // 10 %
        Assert.False(drift.Matches(Item(7, 11, 0)));  // no market price never drifts
    }

    [Fact]
    public void SortByWatchers_PutsListingsWithoutAFigureLast()
    {
        var sorted = ListingGrid.Sort([Item(1, 5, 5, watchers: 1), Item(2, 5, 5), Item(3, 5, 5, watchers: 9)],
            ListingGrid.NormalizeSort("watchers"), desc: true);
        Assert.Equal([3, 1, 2], sorted.Select(i => i.Listing.Id));

        var byDrift = ListingGrid.Sort([Item(1, 10, 10), Item(2, 5, 10), Item(3, 12, 10)], ListingGrid.NormalizeSort("drift"), desc: true);
        Assert.Equal([2, 3, 1], byDrift.Select(i => i.Listing.Id));
    }

    [Theory]
    [InlineData(13, 10, 0.3)]
    [InlineData(10, 0, null)]
    public void DriftOff(double listed, double market, double? off) =>
        Assert.Equal(off is null ? null : (decimal)off, EbayDrift.Off((decimal)listed, (decimal)market));

    [Fact]
    public void SyncParts_ParseNames()
    {
        Assert.Equal(EbaySyncParts.All, EbaySyncController.ParseParts(null));
        Assert.Equal(EbaySyncParts.Orders | EbaySyncParts.Finances, EbaySyncController.ParseParts(["orders", "Finances"]));
    }

    [Fact]
    public void SaleFollowUp_EndsOnlyWhenNoCopyIsLeft()
    {
        Assert.True(new OmniCard.Collection.Sales.EbayListingFollowUp(new EbayListing(), 0, 2, false).Ends);
        Assert.False(new OmniCard.Collection.Sales.EbayListingFollowUp(new EbayListing(), 1, 2, false).Ends);
    }
}

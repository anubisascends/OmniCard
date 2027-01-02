using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using OmniCard.Api.Contracts;

namespace OmniCard.Tests.Web.Personal;

/// <summary>The real app, started in-process as OmniCard Personal on an empty data folder: SQLite files are
/// created and migrated, every request is the owner without signing in, Server-only features aren't there,
/// and requests on behalf of other sites are refused.</summary>
public sealed class PersonalEditionHostTests : IClassFixture<PersonalEditionHostTests.PersonalApp>
{
    private readonly PersonalApp _app;

    public PersonalEditionHostTests(PersonalApp app) => _app = app;

    public sealed class PersonalApp : WebApplicationFactory<Program>
    {
        public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), $"omnicard-personal-host-{Guid.NewGuid():N}");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Edition", "Personal");
            builder.UseSetting("db", DataDirectory);
            builder.UseEnvironment("Testing");
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(DataDirectory, recursive: true); }
            catch (IOException) { } // a background service may still hold a file for a moment
        }
    }

    [Fact]
    public async Task EveryRequest_IsTheOwner_WithoutSigningIn()
    {
        var status = await _app.CreateClient().GetFromJsonAsync<AuthStatusDto>("/api/auth/status");

        Assert.NotNull(status);
        Assert.False(status.AuthRequired);
        Assert.True(status.Authenticated);
        Assert.True(status.IsAdmin);
        Assert.Equal("Personal", status.Edition);
        Assert.Contains("collection.view", status.Permissions!);
        Assert.DoesNotContain("intake.quote", status.Permissions!);
        Assert.DoesNotContain("sales.kiosk.view", status.Permissions!);
        Assert.DoesNotContain("dashboard.sql", status.Permissions!);
        Assert.DoesNotContain("purchasing.view", status.Permissions!);
        Assert.DoesNotContain("sales.holds.view", status.Permissions!);
        Assert.DoesNotContain("inventory.writeoff", status.Permissions!);
        Assert.DoesNotContain("events.view", status.Permissions!);
    }

    [Fact]
    public async Task TheStore_IsSqliteFilesInTheDataFolder()
    {
        var response = await _app.CreateClient().GetAsync("/api/collection?game=Mtg");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(File.Exists(Path.Combine(_app.DataDirectory, "db", "omnicard.db")));
        Assert.True(File.Exists(Path.Combine(_app.DataDirectory, "db", "catalog-scryfall.db")));
    }

    [Theory]
    [InlineData("/api/users")]
    [InlineData("/api/roles")]
    [InlineData("/api/intake/settings")]
    [InlineData("/api/kiosk-queue")]
    [InlineData("/api/kiosk-settings")]
    [InlineData("/api/kiosk/account")]
    [InlineData("/api/email-settings")]
    [InlineData("/api/events")]
    [InlineData("/api/events/settings")]
    [InlineData("/api/google-calendar")]
    [InlineData("/api/google-calendar/callback")]
    [InlineData("/api/kiosk/events")]
    [InlineData("/api/kiosk/account/events")]
    [InlineData("/api/public/browse/events")]
    [InlineData("/api/kiosk/account/buy-list")]
    [InlineData("/api/public/browse/info")]
    [InlineData("/api/public/browse/cards?game=Mtg")]
    [InlineData("/api/stock-transfers")]
    [InlineData("/api/stock-transfers/in-transit")]
    [InlineData("/api/purchasing/orders")]
    [InlineData("/api/purchasing/low-stock")]
    [InlineData("/api/purchasing/suppliers")]
    [InlineData("/api/purchasing/products/1/reorder")]
    [InlineData("/api/locations/movements/1/candidates")]
    [InlineData("/api/customer-buy-list")]
    [InlineData("/api/customer-holds")]
    [InlineData("/api/customer-holds/count")]
    [InlineData("/api/customer-holds/settings")]
    [InlineData("/api/customers/1/buy-list")]
    [InlineData("/api/customers/1/credit")]
    [InlineData("/api/inventory/write-offs?customerId=1")]
    [InlineData("/api/inventory/lots/1/write-off")]
    [InlineData("/api/inventory/products?lowStock=true")]
    [InlineData("/api/reports/shrinkage?from=2026-01-01&to=2026-01-31")]
    [InlineData("/api/reports/shrinkage.csv?from=2026-01-01&to=2026-01-31")]
    [InlineData("/api/reports/write-offs?from=2026-01-01&to=2026-01-31")]
    [InlineData("/api/cardnexus/settings")]
    [InlineData("/api/cardnexus/orders/status")]
    [InlineData("/api/cardnexus/orders/ship-batch?orderIds=1")]
    [InlineData("/api/cardnexus/orders/1/shipping-options")]
    [InlineData("/api/cardnexus/orders/1/packing-slip")]
    [InlineData("/api/cardnexus/listings")]
    [InlineData("/api/cardnexus/financials")]
    [InlineData("/api/cardnexus/financials/orders")]
    [InlineData("/api/cardnexus/financials/statements/1/csv")]
    [InlineData("/api/cardnexus/offers")]
    [InlineData("/api/accounting/chart")]
    [InlineData("/api/accounting/exports")]
    [InlineData("/api/accounting/journal?from=2026-01-01&to=2026-01-31")]
    [InlineData("/api/accounting/sales-tax?from=2026-01-01&to=2026-01-31")]
    public async Task ServerOnlyFeatures_AreNotThere(string path)
    {
        var response = await _app.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/collection")]
    [InlineData("/api/locations")]
    [InlineData("/api/location-types")]
    [InlineData("/api/locations/movements")]
    [InlineData("/api/inventory/products")]
    [InlineData("/api/lists?game=Mtg")]
    [InlineData("/api/trades")]
    [InlineData("/api/buy-list")]
    [InlineData("/api/orders")]
    [InlineData("/api/customers")]
    [InlineData("/api/dashboard/layout")]
    public async Task CollectingAndSelling_StillAnswer(string path)
    {
        var response = await _app.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("{\"type\":\"lowStock\"}", HttpStatusCode.NotFound)]
    [InlineData("{\"type\":\"metric\",\"metric\":\"shrinkageLoss\"}", HttpStatusCode.NotFound)]
    [InlineData("{\"type\":\"metric\",\"metric\":\"totalMarket\"}", HttpStatusCode.OK)]
    public async Task StoreOnlyWidgets_HaveNoData(string widget, HttpStatusCode expected)
    {
        var response = await _app.CreateClient().PostAsync("/api/dashboard/data",
            new StringContent(widget, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task TheSiteList_StillAnswers_WithTheDefaultSite()
    {
        var response = await _app.CreateClient().GetAsync("/api/sites");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"isDefault\":true", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AWriteOnBehalfOfAnotherSite_IsRefused()
    {
        var client = _app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/backups");
        request.Headers.Add("Origin", "https://evil.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ARequestForAnotherHostName_IsRefused()
    {
        var client = _app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/status");
        request.Headers.Host = "rebound.example";

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Backups_CanBeMadeListedAndDownloaded()
    {
        var client = _app.CreateClient();

        var made = await (await client.PostAsync("/api/backups", null)).Content.ReadFromJsonAsync<BackupDto>();
        var list = await client.GetFromJsonAsync<BackupListDto>("/api/backups");
        var download = await client.GetAsync($"/api/backups/{made!.Name}/download");

        Assert.Equal("Manual", made.Kind);
        Assert.Contains(list!.Backups, b => b.Name == made.Name);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/backups/..%2Fomnicard.db/download")).StatusCode);
    }

    [Fact]
    public async Task TheCatalogSummary_ListsEveryGame_EmptyAtFirst()
    {
        var summary = await _app.CreateClient().GetFromJsonAsync<List<CatalogGameSummaryDto>>("/api/catalog/summary");

        Assert.NotNull(summary);
        Assert.Contains(summary, g => g.Game == "Mtg");
        Assert.All(summary, g => Assert.Equal(0, g.SetCount));
    }
}

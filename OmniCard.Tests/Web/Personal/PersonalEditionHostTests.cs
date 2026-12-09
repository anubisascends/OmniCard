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
    public async Task ServerOnlyFeatures_AreNotThere(string path)
    {
        var response = await _app.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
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

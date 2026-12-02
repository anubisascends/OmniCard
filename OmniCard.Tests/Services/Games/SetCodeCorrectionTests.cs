using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;

namespace OmniCard.Tests.Services.Games;

/// <summary>
/// Catalog set-code corrections on a TCGCSV game (FFTCG): TCGplayer gives Journey of Discovery (Opus 27,
/// cards "27-xxx") the code "28", the same as Dreamlike Oceans. The automatic opus fix and admin overrides
/// correct it, keep TCGplayer's code alongside, and retire themselves once TCGplayer changes.
/// Shapes mirror the real TCGCSV data (groups 24481 / 24576 / 24742).
/// </summary>
public class SetCodeCorrectionTests : IDisposable
{
    private const int Journey = 24481, Dreamlike = 24576, Heavensward = 24742;

    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<FinalFantasyDbContext> _factory;
    private readonly string _dataDir;
    private string _journeyAbbreviation = "28";

    public SetCodeCorrectionTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<FinalFantasyDbContext>().UseSqlite(_connection).Options;
        _factory = new FfSetCodeFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "ff-setcodes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private string GroupsJson() => $$"""
    {"results":[
      {"groupId":{{Journey}},"name":"Journey of Discovery","abbreviation":"{{_journeyAbbreviation}}"},
      {"groupId":{{Dreamlike}},"name":"Dreamlike Oceans","abbreviation":"28"},
      {"groupId":{{Heavensward}},"name":"Starter Set: Heavensward","abbreviation":"30"}
    ],"success":true,"errors":[]}
    """;

    private static string Product(int id, int groupId, string number) =>
        $$"""{"productId":{{id}},"name":"Card {{id}}","cleanName":"Card {{id}}","imageUrl":null,"groupId":{{groupId}},"url":null,"extendedData":[{"name":"Number","displayName":"Number","value":"{{number}}"}]}""";

    private static string ProductsFor(string uri)
    {
        IEnumerable<string> products =
            uri.Contains($"/{Journey}/") ? Enumerable.Range(1, 6).Select(i => Product(1000 + i, Journey, $"27-{i:000}R"))
                .Append(Product(1099, Journey, "12-034L"))
            : uri.Contains($"/{Dreamlike}/") ? Enumerable.Range(1, 6).Select(i => Product(2000 + i, Dreamlike, $"28-{i:000}C"))
            // A starter set: its own cards plus reprints with older numbers — too mixed to overrule TCGplayer.
            : uri.Contains($"/{Heavensward}/") ? Enumerable.Range(1, 4).Select(i => Product(3000 + i, Heavensward, $"30-12{i}S"))
                .Concat(Enumerable.Range(1, 3).Select(i => Product(3100 + i, Heavensward, $"6-00{i}C")))
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private FinalFantasyService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new FinalFantasyService(
            new FfSetCodeHttpClientFactory(new FfSetCodeHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson()
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<FinalFantasyService>.Instance);
    }

    private static SetCodeOverride Override(int groupId, string upstream, string code) => new()
    {
        Game = CardGame.FinalFantasy, GroupId = groupId, SetName = "x", UpstreamCode = upstream, SetCode = code,
    };

    private Dictionary<int, (string SetCode, string? Upstream)> CodesByGroup()
    {
        using var ctx = _factory.CreateDbContext();
        return ctx.Cards.AsEnumerable().GroupBy(c => c.GroupId)
            .ToDictionary(g => g.Key, g => (g.Single(c => c.ProductId == g.Min(x => x.ProductId)).SetCode, g.First().UpstreamSetCode));
    }

    [Fact]
    public async Task Download_FixesTheMislabelledOpus_KeepsTcgplayersCode()
    {
        await CreateService().DownloadBulkDataAsync();

        var codes = CodesByGroup();
        Assert.Equal(("27", "28"), codes[Journey]);
        Assert.Equal(("28", "28"), codes[Dreamlike]);
        Assert.Equal(("30", "30"), codes[Heavensward]);
        using var ctx = _factory.CreateDbContext();
        Assert.All(ctx.Cards.Where(c => c.GroupId == Journey), c => Assert.Equal("27", c.SetCode));
    }

    [Fact]
    public async Task GetSetCodes_ReportsSourceAndSharedCodes()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();

        var sets = svc.GetSetCodes([]).ToDictionary(s => s.GroupId);
        Assert.Equal(SetCodeSource.Automatic, sets[Journey].Source);
        Assert.Equal("27", sets[Journey].AutomaticCode);
        Assert.Equal(7, sets[Journey].CardCount);
        Assert.Empty(sets[Journey].SharedWith);
        Assert.Equal(SetCodeSource.Upstream, sets[Dreamlike].Source);
        Assert.Empty(sets[Dreamlike].SharedWith);
    }

    [Fact]
    public async Task ApplySetCodes_OnACatalogStoredBeforeCorrections_ReportsTheSplit()
    {
        // As on a server today: Journey's rows say 28 and there is no UpstreamSetCode yet.
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.AddRange(
                Enumerable.Range(1, 6).Select(i => Card(1000 + i, Journey, "Journey of Discovery", "28", $"27-{i:000}R"))
                    .Concat(Enumerable.Range(1, 6).Select(i => Card(2000 + i, Dreamlike, "Dreamlike Oceans", "28", $"28-{i:000}C"))));
            ctx.HashCorrections.Add(new HashCorrection { ScanHash = 1, CorrectCardId = "1001", SetCode = "28", CreatedAt = DateTime.UtcNow });
            ctx.SaveChanges();
        }

        var changes = await CreateService().ApplySetCodesAsync();

        var change = Assert.Single(changes);
        Assert.Equal((Journey, "28", "27", true), (change.GroupId, change.OldCode, change.NewCode, change.OldCodeStillUsed));
        Assert.Equal(6, change.Cards.Count);
        Assert.Contains(change.Cards, c => c.GameCardId == "1001" && c.CollectorNumber == "27-001R");
        var codes = CodesByGroup();
        Assert.Equal(("27", "28"), codes[Journey]);
        Assert.Equal(("28", "28"), codes[Dreamlike]);
        using var check = _factory.CreateDbContext();
        Assert.Equal("27", check.HashCorrections.Single().SetCode);

        // A second pass has nothing left to do.
        Assert.Empty(await CreateService().ApplySetCodesAsync());
    }

    [Fact]
    public async Task Override_Applies_AndAnOverrideOnTcgplayersCodePinsItAgainstTheAutomaticFix()
    {
        var svc = CreateService();
        svc.SetCodeOverrides = [Override(Dreamlike, "28", "OP28"), Override(Journey, "28", "28")];
        await svc.DownloadBulkDataAsync();

        var codes = CodesByGroup();
        Assert.Equal("OP28", codes[Dreamlike].SetCode);
        Assert.Equal("28", codes[Journey].SetCode);
        var sets = svc.GetSetCodes(svc.SetCodeOverrides).ToDictionary(s => s.GroupId);
        Assert.Equal((SetCodeSource.Override, SetCodeOverrideStatus.Active), (sets[Dreamlike].Source, sets[Dreamlike].OverrideStatus));
        Assert.Equal((SetCodeSource.Upstream, SetCodeOverrideStatus.Active), (sets[Journey].Source, sets[Journey].OverrideStatus));
    }

    [Fact]
    public async Task OverrideRetires_WhenTcgplayerFixesIt_AndFollowsTcgplayerWhenItChangesToSomethingElse()
    {
        var svc = CreateService();
        svc.SetCodeOverrides = [Override(Journey, "28", "27")];
        await svc.DownloadBulkDataAsync();
        Assert.Equal("27", CodesByGroup()[Journey].SetCode);

        _journeyAbbreviation = "27";  // TCGplayer fixed it
        await svc.DownloadBulkDataAsync();
        Assert.Empty(svc.LastSetCodeChanges);
        var info = svc.GetSetCodes(svc.SetCodeOverrides).Single(s => s.GroupId == Journey);
        Assert.Equal((SetCodeOverrideStatus.FixedUpstream, SetCodeSource.Upstream, "27"), (info.OverrideStatus, info.Source, info.SetCode));

        _journeyAbbreviation = "XXVII";  // ...then changed it again
        await svc.DownloadBulkDataAsync();
        info = svc.GetSetCodes(svc.SetCodeOverrides).Single(s => s.GroupId == Journey);
        Assert.Equal((SetCodeOverrideStatus.UpstreamChanged, "XXVII"), (info.OverrideStatus, info.SetCode));
        var change = Assert.Single(svc.LastSetCodeChanges);
        Assert.Equal(("27", "XXVII", false), (change.OldCode, change.NewCode, change.OldCodeStillUsed));
    }

    [Theory]
    [InlineData("28", new[] { "27-001R", "27-002H", "27-003C", "27-004C", "27-005L", "12-034L" }, "27")]
    [InlineData("28", new[] { "28-001R", "28-002R", "28-003C", "28-004C", "28-005C" }, null)]    // agrees
    [InlineData("LGC", new[] { "1-001H", "1-002H", "1-003H", "1-004H", "1-005H" }, null)]       // a named set
    [InlineData("30", new[] { "30-121S", "30-122S", "30-123S", "6-001C", "6-002C", "6-003C" }, null)] // mixed starter
    [InlineData("28", new[] { "27-001R", "27-002R", "27-003R", "27-004R" }, null)]              // too few to tell
    [InlineData("29", new[] { "26-001R/29-001R", "26-002R", "26-003R", "26-004R", "26-005R" }, "26")] // first number counts
    [InlineData("28", new[] { "Re-103C/11-072R", "PR-001", "C-001", "27-001R" }, null)]          // unnumbered by opus
    public void OpusFromNumbers(string upstream, string[] numbers, string? expected) =>
        Assert.Equal(expected, FinalFantasyService.OpusFromNumbers(upstream, numbers));

    private static TcgCsvCard Card(int id, int groupId, string setName, string code, string number) => new()
    {
        ProductId = id, Game = CardGame.FinalFantasy, Name = $"Card {id}", GroupId = groupId,
        SetCode = code, SetName = setName, CollectorNumber = number,
    };
}

file class FfSetCodeHandler(Func<string, string?> route) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = route(request.RequestUri!.ToString());
        return Task.FromResult(body is null
            ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
    }
}

file class FfSetCodeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class FfSetCodeFactory(DbContextOptions<FinalFantasyDbContext> options) : IDbContextFactory<FinalFantasyDbContext>
{
    public FinalFantasyDbContext CreateDbContext() => new(options);
}

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Web.Services;
using OmniCard.Web.Services.ScanBatches;
using Xunit;

namespace OmniCard.Tests.Web.ScanBatches;

public sealed class ScanBatchDiagnosticsServiceTests : IDisposable
{
    private readonly ScanBatchFixture _f = new();
    private readonly TracingMatcher _matcher = new();

    public void Dispose() => _f.Dispose();

    private ScanBatchDiagnosticsService NewService(IScanNormalizer? normalizer = null) =>
        new(_f.Factory, _f.Storage, Path.Combine(_f.DataDir, ScanBatchDiagnosticsService.FolderName), _matcher, _f.Clock,
            NullLogger<ScanBatchDiagnosticsService>.Instance, normalizer);

    private static ScanMatchDto Match(string id, string name) => new()
    {
        Matched = true, Game = "Mtg", GameCardId = id, Name = name, SetCode = "neo", CollectorNumber = "1",
        Confidence = 0.9, Language = "en", ScanHash = "123",
    };

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, ScanBatchStorage.Json);

    /// <summary>A Ready batch: a confirmed match, a corrected one, an unmatched scan the reviewer left alone,
    /// a matched card set to Japanese, and a duplicate with no image of its own.</summary>
    private (int BatchId, List<int> ItemIds) SeedBatch()
    {
        using var db = _f.Db();
        var now = _f.Clock.GetUtcNow().UtcDateTime;
        var batch = new ScanBatch
        {
            Game = CardGame.Mtg, Name = "Binder 3/scans", FolderKey = "Binder 3", Status = ScanBatchStatus.Ready,
            CreatedUtc = now, LastFileUtc = now, SetCodes = "neo", ScannerProfileId = "rs40",
        };
        db.ScanBatches.Add(batch);
        db.SaveChanges();
        var items = new[]
        {
            new ScanBatchItem { OriginalFileName = "a.jpg", Status = ScanBatchItemStatus.Matched, Verified = true, Include = true,
                MatchJson = Json(Match("card-a", "Alpha")) },
            new ScanBatchItem { OriginalFileName = "b.jpg", Status = ScanBatchItemStatus.Matched, Include = true,
                MatchJson = Json(Match("card-wrong", "Wrong")),
                OverrideJson = Json(new ScanSearchResultDto("card-b", "Beta", "neo", "Kamigawa", "2", "R", null)) },
            new ScanBatchItem { OriginalFileName = "c.jpg", Status = ScanBatchItemStatus.Matched,
                MatchJson = Json(new ScanMatchDto { Matched = false, Game = "Mtg", ScanHash = "9" }) },
            new ScanBatchItem { OriginalFileName = "d.jpg", Status = ScanBatchItemStatus.Matched, Language = "ja",
                MatchJson = Json(Match("card-d", "Delta")) },
            new ScanBatchItem { OriginalFileName = "e.jpg", Status = ScanBatchItemStatus.Pending, State = ScanBatchItemState.Duplicate },
        };
        var seq = 0;
        foreach (var item in items)
        {
            item.ScanBatchId = batch.Id;
            item.Sequence = ++seq;
            db.ScanBatchItems.Add(item);
            db.SaveChanges();
            if (item.State == ScanBatchItemState.Duplicate)
                continue;
            item.StoredFileName = item.Id + ".jpg";
            Directory.CreateDirectory(_f.Storage.BatchDirectory(batch.Id));
            File.WriteAllBytes(_f.Storage.ItemPath(batch.Id, item.StoredFileName), Encoding.UTF8.GetBytes(item.OriginalFileName));
            db.SaveChanges();
        }
        return (batch.Id, items.Select(i => i.Id).ToList());
    }

    private static ZipArchive Open(ScanBatchDiagnosticsService service, string jobId, int userId = 1) =>
        ZipFile.OpenRead(service.File(jobId, userId, isAdmin: false)!.Value.Path);

    private static JsonElement ReadJson(ZipArchive zip, string name)
    {
        using var stream = zip.GetEntry(name)!.Open();
        return JsonDocument.Parse(stream).RootElement.Clone();
    }

    private static string ReadText(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task File_HoldsEveryScan_WithItsMatchCorrectionAndOutcome()
    {
        var (batchId, ids) = SeedBatch();
        var service = NewService();

        var job = await service.RunNowAsync(batchId, userId: 1, new ScanBatchDiagnosticsRequest());

        Assert.Equal(ScanBatchDiagnosticsService.Done, job.Status);
        Assert.Equal(5, job.Total);
        Assert.Equal(5, job.Done);
        Assert.StartsWith($"omnicard-scan-diagnostics-{batchId}-Binder_3_scans-", job.FileName);
        using var zip = Open(service, job.Id);
        foreach (var name in new[] { "manifest.json", "items.json", "items.csv", "report.html", "README.md" })
            Assert.NotNull(zip.GetEntry(name));
        Assert.Equal("b.jpg", ReadText(zip, $"scans/0002-{ids[1]}.jpg"));

        var items = ReadJson(zip, "items.json").EnumerateArray().ToList();
        Assert.Equal(["confirmed", "corrected", "unmatched", "unreviewed", "duplicate"],
            items.Select(i => i.GetProperty("outcome").GetString()));
        var corrected = items[1];
        Assert.Equal("card-wrong", corrected.GetProperty("match").GetProperty("gameCardId").GetString());
        Assert.Equal("card-b", corrected.GetProperty("correction").GetProperty("gameCardId").GetString());
        Assert.Equal("correction", corrected.GetProperty("final").GetProperty("source").GetString());
        Assert.Equal(["language: en → ja"], items[3].GetProperty("changes").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(JsonValueKind.Null, items[4].GetProperty("images").GetProperty("scan").ValueKind);

        var manifest = ReadJson(zip, "manifest.json");
        Assert.Equal("Mtg", manifest.GetProperty("batch").GetProperty("game").GetString());
        Assert.Equal("rs40", manifest.GetProperty("batch").GetProperty("settings").GetProperty("scannerProfileId").GetString());
        Assert.Equal(1, manifest.GetProperty("counts").GetProperty("outcomes").GetProperty("corrected").GetInt32());
        Assert.Empty(_matcher.Calls); // no trace asked for
    }

    [Fact]
    public async Task ProblemsOnly_KeepsCorrectedEditedAndUnmatchedCards()
    {
        var (batchId, _) = SeedBatch();
        var service = NewService();

        var job = await service.RunNowAsync(batchId, 1, new ScanBatchDiagnosticsRequest { ProblemsOnly = true });

        using var zip = Open(service, job.Id);
        Assert.Equal(["b.jpg", "c.jpg", "d.jpg"],
            ReadJson(zip, "items.json").EnumerateArray().Select(i => i.GetProperty("originalFileName").GetString()));
        Assert.Equal(5, ReadJson(zip, "manifest.json").GetProperty("counts").GetProperty("items").GetInt32());
    }

    [Fact]
    public async Task Trace_MatchesEachImageAgain_AndKeepsOnlyItsOwnLogLines()
    {
        var (batchId, ids) = SeedBatch();
        var service = NewService(new PassThroughNormalizer());
        _matcher.Results["b.jpg"] = Match("card-b", "Beta");

        var job = await service.RunNowAsync(batchId, 1, new ScanBatchDiagnosticsRequest { IncludeTrace = true });

        Assert.Equal(ScanBatchDiagnosticsService.Done, job.Status);
        Assert.Equal(["a.jpg", "b.jpg", "c.jpg", "d.jpg"], _matcher.Calls); // not the duplicate
        using var zip = Open(service, job.Id);
        var items = ReadJson(zip, "items.json").EnumerateArray().ToList();
        var trace = items[1].GetProperty("trace");
        Assert.True(trace.GetProperty("agreesWithFinal").GetBoolean());
        Assert.False(trace.GetProperty("agreesWithStoredMatch").GetBoolean());
        var log = ReadText(zip, $"trace/0002-{ids[1]}.log");
        Assert.Contains("normalized b.jpg", log);
        Assert.Contains("[DBG] TracingMatcher: reading b.jpg", log);
        Assert.DoesNotContain("a.jpg", log);
        Assert.DoesNotContain("outside", log);
        Assert.Equal(4, ReadJson(zip, "manifest.json").GetProperty("trace").GetProperty("run").GetInt32());
    }

    [Fact]
    public async Task Jobs_AreTheirStartersOrAnAdmins()
    {
        var (batchId, _) = SeedBatch();
        var service = NewService();

        var job = await service.RunNowAsync(batchId, userId: 1, new ScanBatchDiagnosticsRequest());

        Assert.Null(service.Get(job.Id, userId: 2, isAdmin: false));
        Assert.Null(service.File(job.Id, userId: 2, isAdmin: false));
        Assert.NotNull(service.File(job.Id, userId: 2, isAdmin: true));
        Assert.Equal(ScanBatchErrorKind.NotFound,
            Assert.Throws<ScanBatchException>(() => service.Start(9999, 1, new ScanBatchDiagnosticsRequest())).Kind);
    }

    [Fact]
    public async Task OldFiles_AreDeletedADayLater()
    {
        var (batchId, _) = SeedBatch();
        var service = NewService();
        var first = await service.RunNowAsync(batchId, 1, new ScanBatchDiagnosticsRequest());
        var path = service.PathOf(first.Id)!;
        Assert.True(File.Exists(path));

        _f.Clock.Advance(TimeSpan.FromDays(1.5));
        await service.RunNowAsync(batchId, 1, new ScanBatchDiagnosticsRequest());

        Assert.False(File.Exists(path));
        Assert.Null(service.Get(first.Id, 1, isAdmin: true));
    }

    [Fact]
    public void TraceLogging_TakesOmniCardDebugLines_ButOnlyWarningsFromOthers_AndOnlyInsideACapture()
    {
        // As the host sets it up: the console's own levels (Information) stay as they are.
        using var factory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Information).AddMatchTrace());
        var ours = factory.CreateLogger("OmniCard.Web.Services.WebScanMatchingService");
        var ef = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

        ours.LogInformation("before");
        Assert.False(ours.IsEnabled(LogLevel.Debug));
        IReadOnlyList<string> lines;
        using (var scope = MatchTraceCapture.Begin())
        {
            ours.LogDebug("ocr read {Text}", "NEO 001");
            ef.LogInformation("Executed DbCommand");
            ef.LogWarning("slow query");
            lines = scope.Capture.Lines;
        }
        ours.LogInformation("after");

        Assert.Equal(2, lines.Count);
        Assert.EndsWith("[DBG] WebScanMatchingService: ocr read NEO 001", lines[0]);
        Assert.EndsWith("[WRN] Command: slow query", lines[1]);
        Assert.Null(MatchTraceCapture.Current);
    }

    /// <summary>Logs like the real matcher (through an ILogger), one line per image, and answers from
    /// <see cref="Results"/> by the image's content (its file name).</summary>
    private sealed class TracingMatcher : IScanMatcher
    {
        private static readonly ILoggerFactory Factory = LoggerFactory.Create(b => b
            .SetMinimumLevel(LogLevel.Debug)
            .AddProvider(new MatchTraceLoggerProvider()));

        private readonly ILogger _logger = Factory.CreateLogger("OmniCard.Tests.TracingMatcher");
        public List<string> Calls { get; } = [];
        public Dictionary<string, ScanMatchDto> Results { get; } = [];

        public Task<ScanMatchDto> MatchAsync(byte[] imageBytes, CardGame game, bool isFoil,
            IReadOnlyCollection<string>? setCodes = null, string? language = null, CancellationToken ct = default,
            bool photo = false)
        {
            var file = Encoding.UTF8.GetString(imageBytes);
            Calls.Add(file);
            _logger.LogDebug("reading {File}", file);
            // Someone else logging at the same time (another execution context): not part of this capture.
            Thread other;
            using (ExecutionContext.SuppressFlow())
            {
                other = new Thread(() => _logger.LogInformation("outside"));
                other.Start();
            }
            other.Join();
            return Task.FromResult(Results.TryGetValue(file, out var r) ? r : new ScanMatchDto { Matched = false, Game = "Mtg" });
        }

        public static ILogger For(string category) => Factory.CreateLogger(category);
    }

    private sealed class PassThroughNormalizer : IScanNormalizer
    {
        private readonly ILogger _logger = TracingMatcher.For("OmniCard.Web.Services.ScanNormalizationService");

        public ScannerReading Normalize(byte[] image, CardGame game, string? profileId, int? locationId = null)
        {
            _logger.LogInformation("normalized {File}", Encoding.UTF8.GetString(image));
            return new(new(image, false, "pass-through"));
        }
    }
}

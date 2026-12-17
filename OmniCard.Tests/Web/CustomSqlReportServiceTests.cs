using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Audit.Exporters;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Reports;
using OmniCard.Shared.Tags;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services.Dashboard;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Tests.Web;

/// <summary>
/// Reports ▸ Custom SQL reports: saved reports (title unique, SQL checked before it's kept), running a saved one
/// without the right to write SQL but never one's own, the row cap, and printing the result as a PDF or CSV.
/// </summary>
public class CustomSqlReportServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly CustomSqlReportService _reports;

    public CustomSqlReportServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Database.EnsureCreated();
            ctx.Tags.AddRange(Enumerable.Range(1, 12).Select(i => new Tag { Name = $"tag{i:00}" }));
            ctx.SaveChanges();
        }
        var runner = new DashboardSqlRunner(
            [new DashboardSqlTarget(DashboardSqlRunner.MainDatabase, "OmniCard", () => _conn, SqlDialect.Sqlite)]);
        _reports = new CustomSqlReportService(new TestDbContextFactory(_opts), TimeProvider.System, runner,
            new CustomReportLimits(MaxRows: 10, TimeoutSeconds: 5), new CustomReportPdfExporter());
    }

    public void Dispose() => _conn.Dispose();

    private static CustomReportSaveRequest Request(string name, string sql = "SELECT Name FROM Tags ORDER BY Name",
        string? orientation = null) =>
        new() { Name = name, Description = "  Every tag  ", Sql = sql, Orientation = orientation };

    [Fact]
    public void Reports_AreSaved_Changed_Listed_AndDeleted()
    {
        var created = _reports.Create(Request("  Tags  "), 7, "alice");
        Assert.Equal(("Tags", "Every tag", "main", "Auto", "alice"),
            (created.Name, created.Description, created.Database, created.Orientation, created.CreatedByName));

        var changed = _reports.Update(created.Id, Request("All tags", orientation: "landscape"), "bob");
        _reports.Create(Request("Aardvarks"), 7, "alice");

        Assert.Equal(("All tags", "Landscape", "alice", "bob"), (changed.Name, changed.Orientation, changed.CreatedByName, changed.UpdatedByName));
        Assert.Equal(["Aardvarks", "All tags"], _reports.List().Select(r => r.Name));
        using (var ctx = new OmniCardDbContext(_opts))
            Assert.Equal(7, ctx.CustomSqlReports.Single(r => r.Id == created.Id).CreatedByUserId);

        _reports.Delete(created.Id);
        Assert.Equal(404, Assert.Throws<CustomReportException>(() => _reports.Get(created.Id)).Status);
    }

    [Theory]
    [InlineData("", "SELECT 1", 400)]
    [InlineData("Bad", "DELETE FROM Tags", 400)]
    [InlineData("Bad", "SELECT 1; SELECT 2", 400)]
    [InlineData("tags", "SELECT 1", 409)]
    public void BadReports_AreRefused(string name, string sql, int status)
    {
        _reports.Create(Request("Tags"), null, "alice");

        var ex = Assert.Throws<CustomReportException>(() => _reports.Create(Request(name, sql), null, "alice"));

        Assert.Equal(status, ex.Status);
    }

    [Fact]
    public void UnknownDatabase_OrOrientation_IsRefused()
    {
        Assert.Equal(400, Assert.Throws<CustomReportException>(() =>
            _reports.Create(Request("x") with { Database = "Mtg" }, null, "a")).Status);
        Assert.Equal(400, Assert.Throws<CustomReportException>(() =>
            _reports.Create(Request("x", orientation: "sideways"), null, "a")).Status);
    }

    [Fact]
    public async Task SavedReports_RunForReaders_ButOwnSqlNeedsTheRight()
    {
        var saved = _reports.Create(Request("Tags", "SELECT Name, COUNT(*) FROM Tags GROUP BY Name ORDER BY Name"), null, "alice");

        var result = await _reports.RunAsync(new CustomReportRunRequest { ReportId = saved.Id }, canWriteSql: false, default);
        var refused = await Assert.ThrowsAsync<CustomReportException>(() =>
            _reports.RunAsync(new CustomReportRunRequest { ReportId = saved.Id, Sql = "SELECT 1" }, canWriteSql: false, default));

        Assert.Equal(["Name", "COUNT(*)"], result.Columns.Select(c => c.Key));
        Assert.Equal(10, result.Rows.Count);
        Assert.True(result.Truncated);
        Assert.Equal(10, result.MaxRows);
        Assert.True(result.ElapsedMs >= 0);
        Assert.Equal(403, refused.Status);
    }

    [Fact]
    public async Task FailingSql_IsABadRequest_WithTheDatabasesMessage()
    {
        var ex = await Assert.ThrowsAsync<CustomReportException>(() =>
            _reports.RunAsync(new CustomReportRunRequest { Sql = "SELECT Nope FROM Tags" }, canWriteSql: true, default));

        Assert.Equal(400, ex.Status);
        Assert.Contains("Nope", ex.Message);
    }

    [Fact]
    public async Task Export_PrintsAPdf_OrWritesACsv()
    {
        var saved = _reports.Create(Request("Tag list"), null, "alice");

        var (pdf, pdfType, pdfName) = await _reports.ExportAsync(new CustomReportExportRequest { ReportId = saved.Id }, false, default);
        var (csv, csvType, csvName) = await _reports.ExportAsync(new CustomReportExportRequest
        {
            Name = "Mine", Sql = "SELECT Id, Name, NULL AS Empty, '=1+1' AS Formula FROM Tags ORDER BY Id LIMIT 2", Format = "csv",
        }, true, default);

        Assert.Equal(("application/pdf", "%PDF"), (pdfType, Encoding.ASCII.GetString(pdf, 0, 4)));
        Assert.StartsWith("tag-list-", pdfName);
        Assert.EndsWith(".pdf", pdfName);
        Assert.Equal("text/csv", csvType);
        Assert.StartsWith("mine-", csvName);
        // Lines end in Environment.NewLine (like the other report CSVs): split on \n so the test passes on Linux too.
        var lines = Encoding.UTF8.GetString(csv).TrimStart('﻿').Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd('\r')).ToArray();
        Assert.Equal(["Id,Name,Empty,Formula", "1,tag01,,'=1+1", "2,tag02,,'=1+1"], lines);
    }

    [Theory]
    [InlineData(ReportOrientation.Auto, 6, false)]
    [InlineData(ReportOrientation.Auto, 7, true)]
    [InlineData(ReportOrientation.Portrait, 20, false)]
    [InlineData(ReportOrientation.Landscape, 1, true)]
    public void Landscape_FollowsTheColumnsUnlessChosen(ReportOrientation orientation, int columns, bool expected) =>
        Assert.Equal(expected, CustomSqlReportService.Landscape(orientation, columns));

    [Fact]
    public void Values_PrintCleanly()
    {
        Assert.Equal("—", CustomSqlReportService.ForPrint(null, "text"));
        Assert.Equal("Yes", CustomSqlReportService.ForPrint(true, "bool"));
        Assert.Equal("2026-12-16", CustomSqlReportService.ForPrint(new DateTime(2026, 12, 16), "date"));
        Assert.Equal("2026-12-16 14:05", CustomSqlReportService.ForPrint(new DateTime(2026, 12, 16, 14, 5, 0), "date"));
        Assert.Equal("1,234.50", CustomSqlReportService.ForPrint(1234.5m, "money"));
        Assert.Equal("12.5", CustomSqlReportService.ForPrint(12.5d, "number"));
        Assert.Equal("123456", CustomSqlReportService.ForPrint(123456L, "number"));
        Assert.EndsWith("…", CustomSqlReportService.ForPrint(new string('x', 400), "text"));
        Assert.Equal("custom-report", CustomSqlReportService.FileStem("  ¿?  "));
        Assert.Equal("q4-sales-by-game", CustomSqlReportService.FileStem("Q4: Sales / by game!"));
    }

    [Fact]
    public void Pdf_HandlesWideTables_LongValues_AndNoRows()
    {
        var exporter = new CustomReportPdfExporter();
        var columns = Enumerable.Range(1, 18).Select(i => new CustomReportPdfColumn($"Column{i}", i % 2 == 0)).ToList();
        var rows = Enumerable.Range(1, 200)
            .Select(r => (IReadOnlyList<string>)columns.Select((_, i) => i == 0 ? "0x" + new string('A', 64) + "…" : $"{r * i}").ToList())
            .ToList();

        var wide = exporter.Export(new CustomReportPdf("Wide", "A description", DateTime.Now, columns, rows, true, 200, true, "OmniCard"));
        var empty = exporter.Export(new CustomReportPdf("Empty", null, DateTime.Now, [new("Name", false)], [], false, 10, false));
        var none = exporter.Export(new CustomReportPdf("None", null, DateTime.Now, [], [], false, 10, false));

        Assert.All([wide, empty, none], b => Assert.Equal("%PDF", Encoding.ASCII.GetString(b, 0, 4)));
        var weights = CustomReportPdfExporter.Weights(new CustomReportPdf("W", null, DateTime.Now, columns, rows, false, 1, true));
        Assert.Equal(40, weights[0]);
        Assert.Equal(10, weights[1]); // "Column2": 7 × 1.15 → 9, + 1
    }
}

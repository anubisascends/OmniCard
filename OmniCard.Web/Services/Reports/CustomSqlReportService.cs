using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Reports;
using OmniCard.Web.Services.Dashboard;

namespace OmniCard.Web.Services.Reports;

/// <summary>A custom report rule was broken; <see cref="Status"/> is the HTTP status to answer with.</summary>
public sealed class CustomReportException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// What every custom report run may return and take (<c>CustomReports:MaxRows</c>, default 5,000;
/// <c>CustomReports:TimeoutSeconds</c>, default 15), and how long a text value may be before it's cut.
/// </summary>
public sealed record CustomReportLimits(int MaxRows, int TimeoutSeconds, int MaxTextLength = 2000)
{
    public const string Section = "CustomReports";
    public const int DefaultMaxRows = 5000;
    public const int DefaultTimeoutSeconds = 15;

    public static CustomReportLimits From(IConfiguration configuration) => new(
        Math.Clamp(configuration.GetValue<int?>($"{Section}:MaxRows") ?? DefaultMaxRows, 1, 50_000),
        Math.Clamp(configuration.GetValue<int?>($"{Section}:TimeoutSeconds") ?? DefaultTimeoutSeconds, 1, 300));
}

/// <summary>
/// Reports ▸ Custom SQL reports: saved read-only queries (<see cref="CustomSqlReport"/>, shared by everyone who can
/// read reports), running them as a table and printing them as a PDF or CSV.
///
/// <para>Queries go through the same <see cref="DashboardSqlRunner"/> as SQL widgets, with this feature's own
/// targets and <see cref="CustomReportLimits"/>: the dialect's validator first (ScriptDom on SQL Server, a tokenizer
/// plus SQLite's authorizer on Personal), then a transaction that is always rolled back, on a connection that is
/// read-only where the provider allows it. Who may do what is the controller's: running a saved report needs
/// <c>reports.read</c>; anything with SQL of the caller's own, the schema and saving need <c>reports.sql</c>
/// (<paramref name="canWriteSql"/> below).</para>
/// </summary>
public sealed class CustomSqlReportService(
    IDbContextFactory<OmniCardDbContext> factory,
    TimeProvider time,
    DashboardSqlRunner runner,
    CustomReportLimits limits,
    ICustomReportPdfExporter pdf)
{
    public CustomReportLimits Limits => limits;

    public DashboardSqlRunner Runner => runner;

    /// <summary>The SQL the targets speak (<c>SqlServer</c> or <c>Sqlite</c>).</summary>
    public string Dialect => runner.Targets.Count > 0 ? runner.Targets[0].Dialect.ToString() : nameof(SqlDialect.SqlServer);

    public List<CustomReportDto> List()
    {
        using var db = factory.CreateDbContext();
        return db.CustomSqlReports.AsNoTracking().ToList()
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(ToDto)
            .ToList();
    }

    public CustomReportDto Get(int id)
    {
        using var db = factory.CreateDbContext();
        return ToDto(Find(db, id));
    }

    public CustomReportDto Create(CustomReportSaveRequest request, int? userId, string userName)
    {
        var clean = Clean(request);
        using var db = factory.CreateDbContext();
        CheckName(db, clean.Name, null);
        var now = time.GetUtcNow().UtcDateTime;
        var report = new CustomSqlReport
        {
            Name = clean.Name,
            Description = clean.Description,
            Database = clean.Database,
            SqlQuery = clean.Sql,
            Orientation = clean.Orientation,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = userId,
            CreatedByName = userName,
            UpdatedByName = userName,
        };
        db.CustomSqlReports.Add(report);
        Save(db);
        return ToDto(report);
    }

    public CustomReportDto Update(int id, CustomReportSaveRequest request, string userName)
    {
        var clean = Clean(request);
        using var db = factory.CreateDbContext();
        var report = Find(db, id);
        CheckName(db, clean.Name, id);
        report.Name = clean.Name;
        report.Description = clean.Description;
        report.Database = clean.Database;
        report.SqlQuery = clean.Sql;
        report.Orientation = clean.Orientation;
        report.UpdatedAt = time.GetUtcNow().UtcDateTime;
        report.UpdatedByName = userName;
        Save(db);
        return ToDto(report);
    }

    public void Delete(int id)
    {
        using var db = factory.CreateDbContext();
        db.CustomSqlReports.Remove(Find(db, id));
        db.SaveChanges();
    }

    /// <summary>Runs a saved report's query, or the caller's own SQL when <see cref="CustomReportRunRequest.Sql"/> is set.</summary>
    public async Task<CustomReportResultDto> RunAsync(CustomReportRunRequest request, bool canWriteSql, CancellationToken ct)
    {
        var (database, sql, _) = Resolve(request.ReportId, request.Database, request.Sql, canWriteSql);
        return await ExecuteAsync(database, sql, ct);
    }

    /// <summary>The tables and columns a report may read in <paramref name="database"/>.</summary>
    public async Task<DashboardSqlSchemaDto> SchemaAsync(string? database, CancellationToken ct)
    {
        try
        {
            return await runner.SchemaAsync(database, ct);
        }
        catch (DashboardException ex)
        {
            throw new CustomReportException(StatusCodes.Status400BadRequest, ex.Message);
        }
    }

    /// <summary>Runs the query again and prints it: a PDF or a CSV file, with a file name from the title.</summary>
    public async Task<(byte[] Bytes, string ContentType, string FileName)> ExportAsync(
        CustomReportExportRequest request, bool canWriteSql, CancellationToken ct)
    {
        var format = (request.Format ?? "pdf").Trim().ToLowerInvariant();
        if (format is not ("pdf" or "csv"))
            throw new CustomReportException(StatusCodes.Status400BadRequest, "Pick PDF or CSV.");

        var (database, sql, saved) = Resolve(request.ReportId, request.Database, request.Sql, canWriteSql);
        var ownSql = !string.IsNullOrWhiteSpace(request.Sql);
        var title = (ownSql ? request.Name : saved?.Name)?.Trim();
        if (string.IsNullOrWhiteSpace(title))
            title = saved?.Name ?? "Custom report";
        var description = ownSql ? request.Description?.Trim() : saved?.Description;
        var orientation = request.Orientation is { Length: > 0 } o ? ParseOrientation(o) : saved?.Orientation ?? ReportOrientation.Auto;

        var result = await ExecuteAsync(database, sql, ct);
        var now = TimeZoneInfo.ConvertTime(time.GetUtcNow(), time.LocalTimeZone).DateTime;
        var fileName = $"{FileStem(title)}-{now:yyyy-MM-dd}.{format}";

        if (format == "csv")
        {
            var csv = ToCsv(result);
            return (Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray(), "text/csv", fileName);
        }

        var document = new CustomReportPdf(
            title,
            string.IsNullOrWhiteSpace(description) ? null : description,
            now,
            result.Columns.Select(c => new CustomReportPdfColumn(c.Key, c.Kind is "number" or "money")).ToList(),
            result.Rows.Select(r => (IReadOnlyList<string>)r.Select((v, i) => ForPrint(v, result.Columns[i].Kind)).ToList()).ToList(),
            result.Truncated,
            result.MaxRows,
            Landscape(orientation, result.Columns.Count),
            SourceLabel(database));
        return (pdf.Export(document), "application/pdf", fileName);
    }

    /// <summary>Whether a PDF with <paramref name="columns"/> columns is printed sideways.</summary>
    public static bool Landscape(ReportOrientation orientation, int columns) => orientation switch
    {
        ReportOrientation.Landscape => true,
        ReportOrientation.Portrait => false,
        _ => columns > CustomSqlReport.LandscapeAfterColumns,
    };

    // ── Formatting ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>A value as printed: "—" for null, Yes/No, dates without a midnight time, money with two decimals,
    /// other numbers as they are (ids stay ungrouped), long text cut.</summary>
    public static string ForPrint(object? value, string kind) => value switch
    {
        null => "—",
        bool b => b ? "Yes" : "No",
        DateTime dt => dt.TimeOfDay == TimeSpan.Zero ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture),
        decimal m when kind == "money" => m.ToString("N2", CultureInfo.InvariantCulture),
        double d when kind == "money" => d.ToString("N2", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.####", CultureInfo.InvariantCulture),
        double d => d.ToString("0.####", CultureInfo.InvariantCulture),
        float f => f.ToString("0.####", CultureInfo.InvariantCulture),
        IFormattable n => n.ToString(null, CultureInfo.InvariantCulture),
        string s => s.Length > PrintTextLength ? s[..PrintTextLength] + "…" : s,
        _ => value.ToString() ?? "",
    };

    private const int PrintTextLength = 300;

    /// <summary>The result as CSV: a header row, values as the database gave them (dates ISO, numbers invariant),
    /// formula-safe like every other CSV the app writes.</summary>
    public static string ToCsv(CustomReportResultDto result)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', result.Columns.Select(c => SalesReportService.Escape(c.Key))));
        foreach (var row in result.Rows)
            sb.AppendLine(string.Join(',', row.Select(v => SalesReportService.Escape(ForCsv(v)))));
        return sb.ToString();
    }

    private static string ForCsv(object? value) => value switch
    {
        null => "",
        bool b => b ? "true" : "false",
        DateTime dt => dt.ToString(dt.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
        IFormattable n => n.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    /// <summary>A file name stem from a title: letters, digits and dashes.</summary>
    public static string FileStem(string title)
    {
        var sb = new StringBuilder();
        foreach (var c in title.Trim())
        {
            if (char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != '-')
                sb.Append('-');
        }
        var stem = sb.ToString().Trim('-');
        if (stem.Length > 60)
            stem = stem[..60].Trim('-');
        return stem.Length == 0 ? "custom-report" : stem;
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────────────────────

    private sealed record CleanReport(string Name, string? Description, string Database, string Sql, ReportOrientation Orientation);

    private CleanReport Clean(CustomReportSaveRequest request)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length == 0)
            throw new CustomReportException(StatusCodes.Status400BadRequest, "Give the report a title.");
        if (name.Length > CustomSqlReport.MaxNameLength)
            throw new CustomReportException(StatusCodes.Status400BadRequest, $"Titles can be at most {CustomSqlReport.MaxNameLength} characters.");
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (description?.Length > CustomSqlReport.MaxDescriptionLength)
            throw new CustomReportException(StatusCodes.Status400BadRequest, $"Descriptions can be at most {CustomSqlReport.MaxDescriptionLength} characters.");
        var target = TargetOf(request.Database);
        var sql = (request.Sql ?? "").Trim();
        if (DashboardSqlRunner.Validate(target, sql) is { } problem)
            throw new CustomReportException(StatusCodes.Status400BadRequest, problem);
        return new CleanReport(name, description, target.Key, sql, ParseOrientation(request.Orientation));
    }

    private static ReportOrientation ParseOrientation(string? value) =>
        string.IsNullOrWhiteSpace(value) ? ReportOrientation.Auto
        : Enum.TryParse<ReportOrientation>(value.Trim(), ignoreCase: true, out var o) && Enum.IsDefined(o) ? o
        : throw new CustomReportException(StatusCodes.Status400BadRequest, $"Unknown orientation '{value}'.");

    private DashboardSqlTarget TargetOf(string? database)
    {
        if (runner.Targets.Count == 0)
            throw new CustomReportException(StatusCodes.Status404NotFound, "Custom SQL reports aren't available here.");
        try
        {
            return runner.Target(database);
        }
        catch (DashboardException ex)
        {
            throw new CustomReportException(StatusCodes.Status400BadRequest, ex.Message);
        }
    }

    private string? SourceLabel(string database) =>
        runner.Targets.FirstOrDefault(t => string.Equals(t.Key, database, StringComparison.OrdinalIgnoreCase))?.Label;

    /// <summary>The database + SQL to run: the caller's own (needs <paramref name="canWriteSql"/>) or the saved report's.</summary>
    private (string Database, string Sql, CustomSqlReport? Saved) Resolve(int? reportId, string? database, string? sql, bool canWriteSql)
    {
        CustomSqlReport? saved = null;
        if (reportId is { } id)
        {
            using var db = factory.CreateDbContext();
            saved = Find(db, id);
        }
        if (!string.IsNullOrWhiteSpace(sql))
        {
            if (!canWriteSql)
                throw new CustomReportException(StatusCodes.Status403Forbidden,
                    "You don't have permission to write SQL. You can run the saved reports.");
            return (TargetOf(database).Key, sql, saved);
        }
        if (saved is null)
            throw new CustomReportException(StatusCodes.Status400BadRequest, "Enter a SELECT query or pick a saved report.");
        return (TargetOf(saved.Database).Key, saved.SqlQuery, saved);
    }

    private async Task<CustomReportResultDto> ExecuteAsync(string database, string sql, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var data = await runner.RunAsync(database, sql, ct,
                new SqlRunLimits(limits.MaxRows, limits.TimeoutSeconds, limits.MaxTextLength));
            return new CustomReportResultDto
            {
                Columns = data.Columns,
                Rows = data.Rows,
                Truncated = data.Truncated,
                MaxRows = limits.MaxRows,
                ElapsedMs = watch.ElapsedMilliseconds,
            };
        }
        catch (DashboardException ex)
        {
            throw new CustomReportException(StatusCodes.Status400BadRequest, ex.Message);
        }
    }

    private static CustomSqlReport Find(OmniCardDbContext db, int id) =>
        db.CustomSqlReports.FirstOrDefault(r => r.Id == id)
        ?? throw new CustomReportException(StatusCodes.Status404NotFound, "That report no longer exists.");

    private static void CheckName(OmniCardDbContext db, string name, int? exceptId)
    {
        var lower = name.ToLower();
        if (db.CustomSqlReports.Any(r => r.Name.ToLower() == lower && r.Id != exceptId))
            throw new CustomReportException(StatusCodes.Status409Conflict, $"There's already a report called \"{name}\".");
    }

    private static void Save(OmniCardDbContext db)
    {
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException)
        {
            // The unique name index: another save got there between the check and this one.
            throw new CustomReportException(StatusCodes.Status409Conflict, "There's already a report with that title.");
        }
    }

    private static CustomReportDto ToDto(CustomSqlReport r) => new(
        r.Id, r.Name, r.Description, r.Database, r.SqlQuery, r.Orientation.ToString(),
        r.CreatedAt, r.UpdatedAt, r.CreatedByName, r.UpdatedByName);
}

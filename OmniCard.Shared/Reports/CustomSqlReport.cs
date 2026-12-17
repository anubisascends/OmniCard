namespace OmniCard.Shared.Reports;

/// <summary>How a custom report's PDF is laid out: <see cref="Auto"/> turns the page sideways once the query
/// returns more than <see cref="CustomSqlReport.LandscapeAfterColumns"/> columns.</summary>
public enum ReportOrientation
{
    Auto = 0,
    Portrait = 1,
    Landscape = 2,
}

/// <summary>
/// A saved, read-only SQL query that Reports ▸ Custom SQL reports runs, shows as a table and prints
/// (<c>CustomSqlReportService</c>, <c>CustomReportsController</c>). Reports are shared: everyone with
/// <c>reports.read</c> can run the saved ones, writing them needs <c>reports.sql</c>. The user who wrote one is
/// kept by id and name, without a foreign key, so a report outlives its author.
/// </summary>
public class CustomSqlReport
{
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 1000;
    public const int MaxDatabaseLength = 40;
    public const int MaxSqlLength = 20_000;
    public const int LandscapeAfterColumns = 6;

    public int Id { get; set; }

    /// <summary>The report's title (unique, case-insensitive).</summary>
    public string Name { get; set; } = "";

    public string? Description { get; set; }

    /// <summary>The database it reads: <c>main</c> (the store) or a catalog's key, as the SQL runner lists them.</summary>
    public string Database { get; set; } = "main";

    public string SqlQuery { get; set; } = "";

    public ReportOrientation Orientation { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public int? CreatedByUserId { get; set; }

    public string CreatedByName { get; set; } = "";

    public string UpdatedByName { get; set; } = "";
}

using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Inventory;

namespace OmniCard.Web.Services.Reports;

/// <summary>
/// Reports ▸ Shrinkage: copies written off as stolen, lost or damaged (<see cref="WriteOffReasons.Shrinkage"/>), by
/// when they went missing (<see cref="InventoryWriteOff.OccurredAt"/>, server-local days; weeks from Monday). Totals,
/// the per-reason split, the trend and the top games/locations never count a voided record; the ledger lists voided
/// ones only when asked. Filters: reason, game, item type (card / sealed) and location name. Also as CSV and PDF.
/// </summary>
public sealed class ShrinkageReportService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SalesReportService reports,
    IShrinkageReportPdfExporter? pdf = null,
    TimeProvider? clock = null)
{
    public const int MaxRows = 5000;
    public const int TopGroups = 10;

    private sealed record Filter(DateOnly From, DateOnly To, DateTime FromUtc, DateTime ToUtc, string Period, WriteOffReason? Reason,
        CardGame? Game, bool? Cards, string? Location, bool IncludeVoided);

    private Filter Parse(ShrinkageReportRequest request)
    {
        var (fromUtc, toUtc) = reports.Range(request.From, request.To);
        var period = string.IsNullOrWhiteSpace(request.Period) ? "month" : request.Period.Trim().ToLowerInvariant();
        if (!ShrinkageMath.Periods.Contains(period)) throw new ReportRequestException($"Unknown period '{request.Period}'.");
        WriteOffReason? reason = null;
        if (!string.IsNullOrWhiteSpace(request.Reason))
        {
            if (!Enum.TryParse<WriteOffReason>(request.Reason, true, out var r) || !WriteOffReasons.IsShrinkage(r))
                throw new ReportRequestException($"'{request.Reason}' isn't stolen, lost or damaged.");
            reason = r;
        }
        CardGame? game = null;
        if (!string.IsNullOrWhiteSpace(request.Game))
        {
            if (!Enum.TryParse<CardGame>(request.Game, true, out var g) || !Enum.IsDefined(g))
                throw new ReportRequestException($"Unknown game '{request.Game}'.");
            game = g;
        }
        bool? cards = (request.ItemType ?? "").Trim().ToLowerInvariant() switch
        {
            "" or "all" => null,
            "card" or "cards" => true,
            "sealed" => false,
            _ => throw new ReportRequestException($"Unknown item type '{request.ItemType}'."),
        };
        var location = string.IsNullOrWhiteSpace(request.Location) ? null : request.Location.Trim();
        return new Filter(request.From, request.To, fromUtc, toUtc, period, reason, game, cards, location, request.IncludeVoided);
    }

    /// <summary>Shrinkage records in range and scope matching every filter but the location (voided included), oldest
    /// first, plus the location names among them (for the filter's choices).</summary>
    private (List<InventoryWriteOff> Rows, List<string> Locations, Dictionary<int, string> Sites) Load(Filter f, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.InventoryWriteOffs.AsNoTracking()
            .Where(w => w.OccurredAt >= f.FromUtc && w.OccurredAt < f.ToUtc
                        && (w.Reason == WriteOffReason.Stolen || w.Reason == WriteOffReason.Lost || w.Reason == WriteOffReason.Damaged));
        if (siteIds is not null) query = query.Where(w => siteIds.Contains(w.SiteId));
        if (f.Reason is WriteOffReason reason) query = query.Where(w => w.Reason == reason);
        if (f.Game is CardGame game) query = query.Where(w => w.Game == game);
        if (f.Cards is true) query = query.Where(w => w.Category == ProductCategory.Single);
        if (f.Cards is false) query = query.Where(w => w.Category != ProductCategory.Single);
        var rows = query.OrderBy(w => w.OccurredAt).ThenBy(w => w.Id).ToList();
        var locations = rows.Select(w => w.LocationName).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (f.Location is string name)
            rows = rows.Where(w => string.Equals(w.LocationName, name, StringComparison.OrdinalIgnoreCase)).ToList();
        return (rows, locations, InventoryActions.SiteNames(ctx));
    }

    /// <exception cref="ReportRequestException">Bad dates, period, reason, game or item type.</exception>
    public ShrinkageReportDto Report(ShrinkageReportRequest request, IReadOnlyCollection<int>? siteIds)
    {
        var f = Parse(request);
        var (rows, locations, sites) = Load(f, siteIds);
        var counted = rows.Where(w => !w.IsVoided).ToList();

        var byReason = WriteOffReasons.Shrinkage.Select(r => Total(r.ToString(), counted.Where(w => w.Reason == r).ToList())).ToList();
        var trend = ShrinkageMath.Trend(
            counted.Select(w => new ShrinkageMath.Entry(reports.LocalDate(w.OccurredAt), w.Reason, w.Quantity, ShrinkageMath.Loss(w.Quantity, w.UnitCost))),
            f.From, f.To, f.Period);
        var periods = trend.Select(p => new ShrinkagePeriodDto(p.Period, p.Cost, p.Units,
            p.ByReason.Select(r => new ShrinkageTotalDto(r.Reason.ToString(), r.Records, r.Units, r.Cost, 0m, 0)).ToList())).ToList();

        var ledger = (f.IncludeVoided ? rows : counted)
            .OrderByDescending(w => w.OccurredAt).ThenByDescending(w => w.Id).Take(MaxRows)
            .Select(w => InventoryWriteOffService.ToDto(w, sites.GetValueOrDefault(w.SiteId))).ToList();

        return new ShrinkageReportDto(Total(null, counted), byReason, periods,
            Groups(counted, w => DtoMapping.GameId(w.Game) ?? ""), Groups(counted, w => w.LocationName ?? ""), ledger, locations);
    }

    private static ShrinkageTotalDto Total(string? reason, IReadOnlyCollection<InventoryWriteOff> rows) =>
        new(reason, rows.Count, rows.Sum(w => w.Quantity), rows.Sum(w => ShrinkageMath.Loss(w.Quantity, w.UnitCost)),
            rows.Sum(w => Math.Round((w.UnitMarket ?? 0m) * w.Quantity, 2, MidpointRounding.AwayFromZero)),
            rows.Count(w => ShrinkageMath.MissingCost(w.UnitCost)));

    private static List<ShrinkageGroupDto> Groups(IEnumerable<InventoryWriteOff> rows, Func<InventoryWriteOff, string> key) =>
        rows.GroupBy(key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ShrinkageGroupDto(g.Key, g.Sum(w => w.Quantity), g.Sum(w => ShrinkageMath.Loss(w.Quantity, w.UnitCost))))
            .OrderByDescending(g => g.Cost).ThenByDescending(g => g.Units).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Take(TopGroups)
            .ToList();

    // ── Exports ──────────────────────────────────────────────────────────────────────────────────────

    public static readonly string[] CsvColumns =
    [
        "Occurred", "Recorded", "Reason", "Item", "Set", "Type", "Game", "Site", "Location", "Quantity", "Unit cost", "Cost",
        "Missing cost", "Unit market", "Market value", "Note", "Recorded by", "Voided", "Voided by", "Void reason",
    ];

    /// <summary>The ledger as CSV for the accountant (server-local times; voided rows only when asked, marked).</summary>
    public string Csv(ShrinkageReportRequest request, IReadOnlyCollection<int>? siteIds)
    {
        var f = Parse(request);
        var (rows, _, sites) = Load(f, siteIds);
        var zone = (clock ?? TimeProvider.System).LocalTimeZone;
        string Local(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        static string Money(decimal? v) => v is decimal d ? d.ToString("0.00##", CultureInfo.InvariantCulture) : "";

        var csv = new StringBuilder();
        csv.AppendLine(string.Join(',', CsvColumns.Select(SalesReportService.Escape)));
        foreach (var w in rows.Where(w => f.IncludeVoided || !w.IsVoided))
        {
            string[] cells =
            [
                Local(w.OccurredAt), Local(w.CreatedAt), InventoryWriteOffService.ReasonText(w.Reason), w.ProductName, w.SetCode ?? "",
                w.Category == ProductCategory.Single ? "Card" : "Sealed", w.Game?.DisplayName() ?? "", sites.GetValueOrDefault(w.SiteId) ?? "",
                w.LocationName is null ? "" : w.Section is { Length: > 0 } s ? $"{w.LocationName} ▸ {s}" : w.LocationName,
                w.Quantity.ToString(CultureInfo.InvariantCulture), Money(w.UnitCost), Money(ShrinkageMath.Loss(w.Quantity, w.UnitCost)),
                ShrinkageMath.MissingCost(w.UnitCost) ? "Yes" : "", Money(w.UnitMarket),
                w.UnitMarket is decimal m ? Money(Math.Round(m * w.Quantity, 2, MidpointRounding.AwayFromZero)) : "", w.Note ?? "",
                w.CreatedByName, w.VoidedAt is { } v ? Local(v) : "", w.VoidedByName ?? "", w.VoidReason ?? "",
            ];
            csv.AppendLine(string.Join(',', cells.Select(SalesReportService.Escape)));
        }
        return csv.ToString();
    }

    /// <summary>The report as a PDF (summary, trend, ledger).</summary>
    public byte[] Pdf(ShrinkageReportRequest request, IReadOnlyCollection<int>? siteIds)
    {
        if (pdf is null) throw new ReportRequestException("PDF export isn't available.");
        var report = Report(request, siteIds);
        string? siteName = null;
        if (request.SiteId is int siteId)
            using (var ctx = dbFactory.CreateDbContext())
                siteName = ctx.Sites.AsNoTracking().Where(s => s.Id == siteId).Select(s => s.Name).FirstOrDefault();
        var zone = (clock ?? TimeProvider.System).LocalTimeZone;
        var now = TimeZoneInfo.ConvertTimeFromUtc((clock ?? TimeProvider.System).GetUtcNow().UtcDateTime, zone);
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

        var totals = report.ByReason
            .Select(r => new ShrinkagePdfTotal(InventoryWriteOffService.ReasonText(Enum.Parse<WriteOffReason>(r.Reason!)), r.Records, r.Units, r.Cost, r.Market))
            .Append(new ShrinkagePdfTotal("Total", report.Totals.Records, report.Totals.Units, report.Totals.Cost, report.Totals.Market))
            .ToList();
        var period = string.IsNullOrWhiteSpace(request.Period) ? "month" : request.Period.Trim().ToLowerInvariant();
        string PeriodLabel(DateOnly d) => period switch
        {
            "month" => d.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            "week" => "Week of " + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        decimal Of(ShrinkagePeriodDto p, WriteOffReason r) => p.ByReason.FirstOrDefault(x => x.Reason == r.ToString())?.Cost ?? 0m;
        var periods = report.Periods.Where(p => p.Units > 0)
            .Select(p => new ShrinkagePdfPeriod(PeriodLabel(p.Period), p.Units, p.Cost,
                Of(p, WriteOffReason.Stolen), Of(p, WriteOffReason.Lost), Of(p, WriteOffReason.Damaged)))
            .ToList();
        var rows = report.Rows.OrderBy(r => r.OccurredAt).ThenBy(r => r.Id)
            .Select(r => new ShrinkagePdfRow(Local(r.OccurredAt), InventoryWriteOffService.ReasonText(Enum.Parse<WriteOffReason>(r.Reason)),
                r.ProductName, r.SetCode, Enum.TryParse<CardGame>(r.Game, out var g) ? g.DisplayName() : r.Game, r.LocationName,
                r.Quantity, r.TotalCost, r.UnitMarket is null ? null : r.TotalMarket, r.MissingCost, r.Note, r.CreatedByName, r.VoidedAt is not null))
            .ToList();

        var scope = new List<string>();
        if (!string.IsNullOrWhiteSpace(siteName)) scope.Add(siteName);
        if (!string.IsNullOrWhiteSpace(request.Reason)) scope.Add(request.Reason);
        if (Enum.TryParse<CardGame>(request.Game, true, out var game) && Enum.IsDefined(game)) scope.Add(game.DisplayName());
        if (!string.IsNullOrWhiteSpace(request.ItemType) && request.ItemType != "all") scope.Add(request.ItemType == "sealed" ? "Sealed" : "Cards");
        if (!string.IsNullOrWhiteSpace(request.Location)) scope.Add(request.Location);

        return pdf.Export(new ShrinkageReportPdf("Shrinkage report",
            $"{request.From:yyyy-MM-dd} to {request.To:yyyy-MM-dd}", scope.Count == 0 ? null : string.Join(" · ", scope), now,
            totals, periods, rows));
    }
}

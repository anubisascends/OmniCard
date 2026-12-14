using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Security;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Web.Services.Staff;

/// <summary>What to read from the audit log. Dates are UTC instants (the caller turns local days into them).</summary>
public sealed record AuditQuery(
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    IReadOnlyCollection<string>? Kinds = null,
    int? UserId = null,
    int? OrderId = null,
    IReadOnlyCollection<int>? SiteIds = null,
    string? Text = null,
    bool SiteEventsOnly = false);

/// <summary>Reads the audit log (Settings ▸ Audit log): filtered, newest first, paged, or as CSV.</summary>
public sealed class AuditLogService(IDbContextFactory<OmniCardDbContext> dbFactory)
{
    public const int MaxPageSize = 200;
    public const int MaxCsvRows = 100_000;

    public AuditPageDto Page(AuditQuery query, int page, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        page = Math.Max(1, page);
        using var ctx = dbFactory.CreateDbContext();
        var filtered = Filter(ctx, query);
        var total = filtered.Count();
        var rows = filtered.OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new AuditPageDto(ToDtos(ctx, rows), total, page, pageSize);
    }

    public string Csv(AuditQuery query)
    {
        using var ctx = dbFactory.CreateDbContext();
        var rows = Filter(ctx, query).OrderBy(a => a.At).ThenBy(a => a.Id).Take(MaxCsvRows).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("At (UTC),Kind,User,Approved by,Site,Order,Customer,Amount,Summary,Reason,Details");
        foreach (var e in ToDtos(ctx, rows))
        {
            string[] cells =
            [
                e.At.ToString("yyyy-MM-dd HH:mm:ss"), e.Kind, e.UserName, e.ApprovedByName ?? "", e.SiteName ?? "",
                e.OrderId?.ToString() ?? "", e.CustomerName ?? "",
                e.Amount?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                e.Summary, e.Reason ?? "", e.Details ?? "",
            ];
            sb.AppendLine(string.Join(",", cells.Select(SalesReportService.Escape)));
        }
        return sb.ToString();
    }

    /// <summary>The people named in the log (for the person filter), by name.</summary>
    public IReadOnlyList<PinPersonDto> People()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.AuditEvents.AsNoTracking()
            .Where(a => a.UserId != null)
            .GroupBy(a => a.UserId!.Value)
            .Select(g => new { Id = g.Key, Name = g.Max(a => a.UserName) })
            .AsEnumerable()
            .Select(p => new PinPersonDto(p.Id, p.Name ?? ""))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IQueryable<AuditEvent> Filter(OmniCardDbContext ctx, AuditQuery q)
    {
        var rows = ctx.AuditEvents.AsNoTracking().AsQueryable();
        if (q.FromUtc is DateTime from) rows = rows.Where(a => a.At >= from);
        if (q.ToUtc is DateTime to) rows = rows.Where(a => a.At < to);
        if (q.Kinds is { Count: > 0 } kinds)
        {
            var list = kinds.ToList();
            rows = rows.Where(a => list.Contains(a.Kind));
        }
        if (q.UserId is int user) rows = rows.Where(a => a.UserId == user || a.ApprovedByUserId == user);
        if (q.OrderId is int order) rows = rows.Where(a => a.OrderId == order);
        if (q.SiteIds is { } sites)
        {
            // Events at a site the reader can't see are left out; events at no site (a PIN lockout) stay.
            var list = sites.ToList();
            rows = q.SiteEventsOnly
                ? rows.Where(a => a.SiteId != null && list.Contains(a.SiteId.Value))
                : rows.Where(a => a.SiteId == null || list.Contains(a.SiteId.Value));
        }
        if (!string.IsNullOrWhiteSpace(q.Text))
        {
            var text = q.Text.Trim();
            rows = rows.Where(a => a.Summary.Contains(text) || (a.Reason != null && a.Reason.Contains(text)) || a.UserName.Contains(text));
        }
        return rows;
    }

    private static IReadOnlyList<AuditEventDto> ToDtos(OmniCardDbContext ctx, IReadOnlyList<AuditEvent> rows)
    {
        var siteIds = rows.Where(r => r.SiteId != null).Select(r => r.SiteId!.Value).Distinct().ToList();
        var sites = ctx.Sites.AsNoTracking().Where(s => siteIds.Contains(s.Id)).ToDictionary(s => s.Id, s => s.Name);
        var customerIds = rows.Where(r => r.CustomerId != null).Select(r => r.CustomerId!.Value).Distinct().ToList();
        var customers = ctx.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
        return rows.Select(r => new AuditEventDto(r.Id, DateTime.SpecifyKind(r.At, DateTimeKind.Utc), r.Kind, r.UserId, r.UserName,
            r.ApprovedByUserId, r.ApprovedByName, r.SiteId, r.SiteId is int s ? sites.GetValueOrDefault(s) : null, r.OrderId,
            r.CustomerId, r.CustomerId is int c ? customers.GetValueOrDefault(c) : null, r.Amount, r.Summary, r.Reason, r.Details)).ToList();
    }
}

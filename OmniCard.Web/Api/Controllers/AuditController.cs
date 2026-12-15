using System.Text;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Settings ▸ Audit log (<c>/api/audit</c>): what staff did that the owner may want to check (price overrides,
/// discounts, voids, refunds, adjustments, register counts, reprices, PIN lockouts, registers). Read-only.
/// Days are the server's local days, both included. Events at sites the reader can't see are left out.
/// </summary>
[ServerEditionOnly]
[RequirePermission(Permissions.AuditRead)]
public sealed class AuditController(AuditLogService audit, RequestSiteAccess siteAccess, TimeProvider clock) : ApiControllerBase
{
    [HttpGet]
    public ActionResult<AuditPageDto> List([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? kind,
        [FromQuery] int? userId, [FromQuery] int? orderId, [FromQuery] int? siteId, [FromQuery] string? q,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        audit.Page(Query(from, to, kind, userId, orderId, siteId, q), page, pageSize);

    [HttpGet("audit.csv")]
    public ActionResult Csv([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? kind,
        [FromQuery] int? userId, [FromQuery] int? orderId, [FromQuery] int? siteId, [FromQuery] string? q)
    {
        var csv = audit.Csv(Query(from, to, kind, userId, orderId, siteId, q));
        // A BOM so Excel reads the names as UTF-8.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
        var stamp = clock.GetLocalNow().ToString("yyyy-MM-dd");
        return File(bytes, "text/csv", $"audit-log-{stamp}.csv");
    }

    /// <summary>The kinds of event and the people the log names, for the filters.</summary>
    [HttpGet("filters")]
    public ActionResult<object> Filters() => new { kinds = AuditKinds.All, people = audit.People() };

    private AuditQuery Query(DateOnly? from, DateOnly? to, string? kind, int? userId, int? orderId, int? siteId, string? q)
    {
        var kinds = string.IsNullOrWhiteSpace(kind)
            ? null
            : kind.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(k => AuditKinds.All.Contains(k)).ToList();
        return new AuditQuery(
            from is DateOnly f ? StartOfDayUtc(f) : null,
            to is DateOnly t ? StartOfDayUtc(t.AddDays(1)) : null,
            kinds, userId, orderId, siteAccess.Current.ScopeTo(siteId), q, SiteEventsOnly: siteId is not null);
    }

    private DateTime StartOfDayUtc(DateOnly day)
    {
        var zone = clock.LocalTimeZone;
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
}

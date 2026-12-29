using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.Reports;

/// <summary>A pick report request that can't be done: <see cref="StatusCode"/> is the HTTP status to answer with.</summary>
public sealed class PickReportException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>Who may move which copies while checking a pick report off (the caller's permissions).</summary>
public sealed record PickMoveRights(bool Singles, bool Sealed)
{
    public static readonly PickMoveRights All = new(true, true);
    public static readonly PickMoveRights None = new(false, false);

    public bool For(ProductCategory category) => category == ProductCategory.Single ? Singles : Sealed;
}

/// <summary>
/// Pick reports: lots picked on Reports ▸ Stock aging, saved under a short code (<see cref="NewCode"/>) and printed
/// with that code as a barcode, then opened again by the code (typed or scanned) to check each line off: <b>move</b>
/// puts the copies in a chosen location (through the location rules: <see cref="LanePlacer"/>, <see cref="DeckOrigin"/>,
/// a Move movement; only copies that aren't listed or reserved, split off when the lot keeps others), <b>confirm</b>
/// records where copies moved on another screen are, <b>skip</b> leaves them. Lines are snapshots; where a lot is now
/// is read live. A user sees a report only when they can read every site its lines came from. Writes run under one lock.
/// </summary>
public sealed class PickReportService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SellableStockService stock,
    TimeProvider? clock = null)
{
    public const int MaxLines = 500;
    public const string CodePrefix = "PK-";

    /// <summary>Letters and digits that can't be mistaken for one another when typed off paper (no 0/O, 1/I).</summary>
    private const string CodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const int CodeLength = 6;

    private readonly object _lock = new();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    // ── Codes ────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A new random code: <c>PK-</c> and six characters.</summary>
    public static string NewCode() =>
        CodePrefix + string.Concat(Enumerable.Range(0, CodeLength).Select(_ => CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]));

    /// <summary>
    /// What someone typed or scanned, as a stored code: case, spaces and dashes don't matter and the <c>PK</c> may be
    /// left off (<c>pk 7kq2mx</c>, <c>7KQ2MX</c> → <c>PK-7KQ2MX</c>). Null when nothing is left.
    /// </summary>
    public static string? NormalizeCode(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var plain = new string(input.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (plain.StartsWith("PK", StringComparison.Ordinal) && plain.Length > CodeLength) plain = plain[2..];
        return plain.Length == 0 ? null : CodePrefix + plain;
    }

    // ── Making one ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Saves a pick report of these lots' unlisted copies, ordered by site, location and pocket so the sheet
    /// walks the shelves. A lot that's gone, or whose copies are all listed now, is refused (409) naming it.</summary>
    public PickReportDto Create(CreatePickReportRequest request, SiteAccess access, InventoryActor who)
    {
        var ids = (request.LotIds ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new PickReportException(400, "Pick at least one item.");
        if (ids.Count > MaxLines) throw new PickReportException(400, $"A pick report holds at most {MaxLines} items.");
        if (request.SiteId is int site && !access.CanRead(site)) throw new PickReportException(404, "Site not found.");

        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var lots = ctx.Lots.AsNoTracking().Include(l => l.Product).Where(l => ids.Contains(l.Id)).ToList();
            var locations = Locations(ctx, lots.Select(l => l.LocationId));
            var listed = InventoryActions.ListedCopies(ctx, ids);
            var today = LocalDate(Now);

            var missing = ids.Count - lots.Count;
            var unreadable = lots.Where(l => !access.CanRead(SiteOf(locations, l.LocationId))).ToList();
            if (missing > 0 || unreadable.Count > 0)
                throw new PickReportException(404, "Some of the items are no longer in stock. Refresh the report and try again.");
            var unavailable = lots.Where(l => l.IsTraded || l.IsMissing || l.Quantity - listed.GetValueOrDefault(l.Id) <= 0)
                .Select(l => l.Product.Name).ToList();
            if (unavailable.Count > 0)
                throw new PickReportException(409,
                    $"No longer in stock or now listed for sale: {string.Join(", ", unavailable.Take(5))}{(unavailable.Count > 5 ? "…" : "")}. Refresh the report and try again.");

            var lines = lots
                .Select(l =>
                {
                    var location = l.LocationId is int id && locations.TryGetValue(id, out var loc) ? loc : null;
                    return new PickReportLine
                    {
                        LotId = l.Id,
                        ProductId = l.ProductId,
                        Category = l.Product.Category,
                        Game = l.Product.Game,
                        ProductName = Cut(l.Product.Name, 500)!,
                        SetCode = Cut(l.Product.SetCode, 50),
                        CollectorNumber = Cut(l.Product.CollectorNumber, 50),
                        Condition = Cut(l.Condition, 50),
                        Foil = l.Product.Foil,
                        Quantity = l.Quantity - listed.GetValueOrDefault(l.Id),
                        DaysAging = Math.Max(0, today.DayNumber - LocalDate(l.AcquisitionDate).DayNumber),
                        SourceLocationId = location is null ? null : l.LocationId,
                        SourceLocationName = Cut(location?.Name, 256),
                        SourceSection = Cut(l.Section, 100),
                        SourcePage = l.Page,
                        SourceSlot = l.Slot,
                        SourceSiteId = location?.SiteId ?? Site.DefaultSiteId,
                    };
                })
                .OrderBy(l => l.SourceSiteId)
                .ThenBy(l => l.SourceLocationName ?? "\uffff", StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.SourceSection ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.SourcePage ?? int.MaxValue).ThenBy(l => l.SourceSlot ?? int.MaxValue)
                .ThenBy(l => l.ProductName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            for (var i = 0; i < lines.Count; i++) lines[i].Position = i;

            var report = new PickReport
            {
                Code = UniqueCode(ctx),
                Status = PickReportStatus.Open,
                SiteId = request.SiteId,
                Note = InventoryActions.Text(request.Note, PickReport.MaxNoteLength),
                CreatedAt = Now,
                CreatedByUserId = who.UserId,
                CreatedByName = Cut(who.Name, 256) ?? "",
                Lines = lines,
            };
            ctx.PickReports.Add(report);
            ctx.SaveChanges();
            return ToDto(ctx, report, access);
        }
    }

    private static string UniqueCode(OmniCardDbContext ctx)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var code = NewCode();
            if (!ctx.PickReports.Any(r => r.Code == code)) return code;
        }
        throw new InvalidOperationException("Couldn't find a free pick report code.");
    }

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Pick reports the caller can read, newest first. <paramref name="siteId"/> keeps those with a line from
    /// that site; <paramref name="openOnly"/> those with a line still to check.</summary>
    public IReadOnlyList<PickReportSummaryDto> List(SiteAccess access, int? siteId, bool openOnly, int take = 50)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = Readable(ctx, access);
        if (siteId is int site) query = query.Where(r => r.Lines.Any(l => l.SourceSiteId == site));
        if (openOnly) query = query.Where(r => r.Status != PickReportStatus.Completed);
        var reports = query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(Math.Clamp(take, 1, 200))
            .Select(r => new
            {
                r.Id, r.Code, r.Status, r.CreatedAt, r.CreatedByName, r.SiteId, r.CompletedAt,
                Lines = r.Lines.Count,
                Copies = r.Lines.Sum(l => (int?)l.Quantity) ?? 0,
                Verified = r.Lines.Count(l => l.Outcome != PickLineOutcome.Pending),
            })
            .ToList();
        var sites = InventoryActions.SiteNames(ctx);
        return reports.Select(r => new PickReportSummaryDto(r.Id, r.Code, r.Status.ToString(), r.CreatedAt.AsUtc(), r.CreatedByName,
            r.SiteId is int s ? sites.GetValueOrDefault(s) : null, r.Lines, r.Copies, r.Verified, r.CompletedAt.AsUtc())).ToList();
    }

    /// <summary>The report with a code typed or scanned (404 when there's none the caller can read).</summary>
    public PickReportDto Find(string? code, SiteAccess access)
    {
        var normalized = NormalizeCode(code) ?? throw new PickReportException(400, "Type or scan a pick report code.");
        using var ctx = dbFactory.CreateDbContext();
        var report = Readable(ctx, access).Include(r => r.Lines).AsNoTracking().FirstOrDefault(r => r.Code == normalized)
                     ?? throw new PickReportException(404, $"No pick report {normalized}.");
        return ToDto(ctx, report, access);
    }

    public PickReportDto Get(int id, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ToDto(ctx, Load(ctx, id, access, tracked: false), access);
    }

    /// <summary>The report and its site's name, for the PDF.</summary>
    public (PickReport Report, string? SiteName) ForPdf(int id, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        var report = Load(ctx, id, access, tracked: false);
        var siteName = report.SiteId is int s ? ctx.Sites.AsNoTracking().Where(x => x.Id == s).Select(x => x.Name).FirstOrDefault() : null;
        return (report, siteName);
    }

    /// <summary>Reports every line of which comes from a site the caller can read (no filter when they can read
    /// every site).</summary>
    private static IQueryable<PickReport> Readable(OmniCardDbContext ctx, SiteAccess access)
    {
        var query = ctx.PickReports.AsQueryable();
        if (access.ReadableSiteIds is { } readable)
        {
            var hidden = ctx.Sites.AsNoTracking().Select(s => s.Id).ToList().Except(readable).ToList();
            if (hidden.Count > 0)
                query = query.Where(r => !r.Lines.Any(l => hidden.Contains(l.SourceSiteId)));
        }
        return query;
    }

    private static PickReport Load(OmniCardDbContext ctx, int id, SiteAccess access, bool tracked)
    {
        var query = Readable(ctx, access).Include(r => r.Lines);
        var report = (tracked ? query : query.AsNoTracking()).FirstOrDefault(r => r.Id == id);
        return report ?? throw new PickReportException(404, "Pick report not found.");
    }

    // ── Checking off ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Checks lines off (see <see cref="VerifyPickLinesRequest"/>). Lines already checked are left as they are. Every
    /// line is checked before anything changes, so one that can't be done (gone, still in its old place for a
    /// confirm, a location that won't take it, no right to move it) changes nothing and says which.
    /// </summary>
    public PickReportDto Verify(int id, VerifyPickLinesRequest request, SiteAccess access, InventoryActor who, PickMoveRights rights)
    {
        var action = (request.Action ?? "").Trim().ToLowerInvariant();
        if (action is not ("move" or "confirm" or "skip"))
            throw new PickReportException(400, $"Unknown action '{request.Action}'.");
        var lineIds = (request.LineIds ?? []).Distinct().ToList();
        if (lineIds.Count == 0) throw new PickReportException(400, "Pick at least one line.");
        if (action == "move" && request.DestinationLocationId is null)
            throw new PickReportException(400, "Choose where the items went.");

        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var report = Load(ctx, id, access, tracked: true);
            var lines = report.Lines.Where(l => lineIds.Contains(l.Id)).ToList();
            if (lines.Count != lineIds.Count) throw new PickReportException(404, "A line isn't on this pick report.");
            var pending = lines.Where(l => l.Outcome == PickLineOutcome.Pending).ToList();
            if (pending.Count == 0) return ToDto(ctx, report, access);

            var lotIds = pending.Select(CurrentLotId).ToList();
            var lots = ctx.Lots.Include(l => l.Product).Where(l => lotIds.Contains(l.Id)).ToDictionary(l => l.Id);
            var locations = Locations(ctx, lots.Values.Select(l => l.LocationId).Append(request.DestinationLocationId));
            InventoryLot? LotOf(PickReportLine line) =>
                lots.TryGetValue(CurrentLotId(line), out var lot) && !IsGone(lot) ? lot : null;
            int SiteNow(PickReportLine line) => LotOf(line) is { } lot ? SiteOf(locations, lot.LocationId) : line.SourceSiteId;

            foreach (var line in pending)
                if (!access.CanWrite(SiteNow(line)))
                    throw new PickReportException(403, $"{line.ProductName} is at a site you can only look at.");

            var now = Now;
            void Check(PickReportLine line, PickLineOutcome outcome, int? locationId, string? section)
            {
                line.Outcome = outcome;
                line.DestinationLocationId = locationId;
                line.DestinationLocationName = locationId is int l && locations.TryGetValue(l, out var loc) ? Cut(loc.Name, 256) : null;
                line.DestinationSection = Cut(section, 100);
                line.VerifiedAt = now;
                line.VerifiedByUserId = who.UserId;
                line.VerifiedByName = Cut(who.Name, 256);
            }

            switch (action)
            {
                case "skip":
                    foreach (var line in pending) Check(line, PickLineOutcome.Skipped, null, null);
                    break;

                case "confirm":
                {
                    var stillThere = pending.Where(l => LotOf(l) is not { } lot || lot.LocationId == l.SourceLocationId).ToList();
                    if (stillThere.Count > 0)
                        throw new PickReportException(409, LotOf(stillThere[0]) is null
                            ? $"{stillThere[0].ProductName} is no longer in stock: skip it instead."
                            : $"{stillThere[0].ProductName} is still in {stillThere[0].SourceLocationName ?? "its old place"}: choose where it went to move it.");
                    foreach (var line in pending)
                    {
                        var lot = LotOf(line)!;
                        line.MovedLotId = lot.Id;
                        Check(line, PickLineOutcome.Confirmed, lot.LocationId, lot.Section);
                    }
                    break;
                }

                case "move":
                    Move(ctx, report.Code, pending, request.DestinationLocationId!.Value, request.Lane, LotOf, locations, access, rights, Check);
                    break;
            }

            UpdateStatus(report, now);
            ctx.SaveChanges();
            return ToDto(ctx, report, access);
        }
    }

    private void Move(OmniCardDbContext ctx, string code, List<PickReportLine> pending, int destinationId, string? lane,
        Func<PickReportLine, InventoryLot?> lotOf, Dictionary<int, LocationInfo> locations, SiteAccess access,
        PickMoveRights rights, Action<PickReportLine, PickLineOutcome, int?, string?> check)
    {
        if (!locations.TryGetValue(destinationId, out var destination))
            throw new PickReportException(404, "That location no longer exists.");
        if (!access.CanWrite(destination.SiteId))
            throw new PickReportException(403, $"You can't put stock into {destination.Name}.");

        var gone = pending.FirstOrDefault(l => lotOf(l) is null);
        if (gone is not null)
            throw new PickReportException(409, $"{gone.ProductName} is no longer in stock (sold, removed or traded): skip it instead.");
        var notAllowed = pending.FirstOrDefault(l => !rights.For(l.Category));
        if (notAllowed is not null)
            throw new PickReportException(403, notAllowed.Category == ProductCategory.Single
                ? "You don't have the right to move cards in the collection."
                : "You don't have the right to edit sealed inventory.");

        // Where each line's copies go, and how many can go: never copies that are listed for sale or reserved
        // (orders, pre-orders, kiosk holds) — those stay in the lot.
        var placer = new LanePlacer(ctx);
        var toMove = pending.Where(l => lotOf(l)!.LocationId != destinationId).ToList();
        var lotIds = toMove.Select(l => lotOf(l)!.Id).ToList();
        var listed = InventoryActions.ListedCopies(ctx, lotIds);
        var reserved = toMove.Count > 0 ? stock.ReservedCopies(ctx) : new Dictionary<int, int>();
        var plans = new List<(PickReportLine Line, InventoryLot Lot, int Copies, string? Section)>();
        foreach (var line in toMove)
        {
            var lot = lotOf(line)!;
            string? section;
            try
            {
                section = placer.SectionFor(destinationId, lot.Product.Game, lane, department: LocationDepartments.Of(lot.Product));
            }
            catch (LocationRuleException ex)
            {
                throw new PickReportException(409, ex.Message);
            }
            var free = lot.Quantity - listed.GetValueOrDefault(lot.Id) - reserved.GetValueOrDefault(lot.Id);
            var copies = Math.Min(line.Quantity, free);
            if (copies <= 0)
                throw new PickReportException(409, $"{line.ProductName}: its copies are now listed for sale or on an order, so they can't move.");
            plans.Add((line, lot, copies, section));
        }

        // Lines already in the destination are only confirmed there.
        foreach (var line in pending.Except(toMove))
        {
            var lot = lotOf(line)!;
            line.MovedLotId = lot.Id;
            check(line, PickLineOutcome.Confirmed, destinationId, lot.Section);
        }

        var splits = new List<(PickReportLine Line, int FromLotId, InventoryLot Split)>();
        var tags = ctx.LotTags.Where(t => lotIds.Contains(t.LotId)).ToList();
        foreach (var (line, lot, copies, section) in plans)
        {
            if (copies >= lot.Quantity)
            {
                DeckOrigin.BeforeMove(ctx, lot, destinationId);
                lot.LocationId = destinationId;
                lot.Page = null;
                lot.Slot = null;
                lot.Section = section;
                line.MovedLotId = lot.Id;
                ctx.Movements.Add(new InventoryMovement
                {
                    ProductId = lot.ProductId, LotId = lot.Id, Type = MovementType.Move, Quantity = copies, Note = $"Pick report {code}",
                });
            }
            else
            {
                // Only some of the lot's copies go: they become a lot of their own (with the lot's tags) and the rest stay.
                lot.Quantity -= copies;
                var split = new InventoryLot
                {
                    ProductId = lot.ProductId,
                    Quantity = copies,
                    UnitCost = lot.UnitCost,
                    AcquisitionDate = lot.AcquisitionDate,
                    Source = lot.Source,
                    Condition = lot.Condition,
                    Language = lot.Language,
                    Note = lot.Note,
                    LocationId = destinationId,
                    Section = section,
                };
                DeckOrigin.ForSplit(ctx, lot, split, destinationId);
                ctx.Lots.Add(split);
                splits.Add((line, lot.Id, split));
            }
            line.MovedQuantity = copies;
            check(line, PickLineOutcome.Moved, destinationId, section);
        }

        if (splits.Count == 0) return;
        // Split lots get their ids on save; their tags and movements follow.
        ctx.SaveChanges();
        foreach (var (line, fromLotId, split) in splits)
        {
            line.MovedLotId = split.Id;
            foreach (var tag in tags.Where(t => t.LotId == fromLotId))
                ctx.LotTags.Add(new LotTag { LotId = split.Id, TagId = tag.TagId });
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = split.ProductId, LotId = split.Id, Type = MovementType.Move, Quantity = split.Quantity, Note = $"Pick report {code}",
            });
        }
    }

    /// <summary>Puts checked lines back to not checked. A line whose copies OmniCard moved can't be: move them back
    /// on the location's page if they shouldn't have gone.</summary>
    public PickReportDto Reset(int id, ResetPickLinesRequest request, SiteAccess access)
    {
        var lineIds = (request.LineIds ?? []).Distinct().ToList();
        if (lineIds.Count == 0) throw new PickReportException(400, "Pick at least one line.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var report = Load(ctx, id, access, tracked: true);
            var lines = report.Lines.Where(l => lineIds.Contains(l.Id)).ToList();
            if (lines.Count != lineIds.Count) throw new PickReportException(404, "A line isn't on this pick report.");
            if (lines.FirstOrDefault(l => l.Outcome == PickLineOutcome.Moved) is { } moved)
                throw new PickReportException(409, $"{moved.ProductName} was moved by this report; move it back from its location instead.");
            foreach (var line in lines.Where(l => !access.CanWrite(l.SourceSiteId)))
                throw new PickReportException(403, $"{line.ProductName} is at a site you can only look at.");
            foreach (var line in lines)
            {
                line.Outcome = PickLineOutcome.Pending;
                line.DestinationLocationId = null;
                line.DestinationLocationName = null;
                line.DestinationSection = null;
                line.MovedLotId = null;
                line.MovedQuantity = null;
                line.VerifiedAt = null;
                line.VerifiedByUserId = null;
                line.VerifiedByName = null;
            }
            UpdateStatus(report, Now);
            ctx.SaveChanges();
            return ToDto(ctx, report, access);
        }
    }

    /// <summary>Open until a line is checked, partly verified until every line is, then completed.</summary>
    public static void UpdateStatus(PickReport report, DateTime now)
    {
        var done = report.Lines.Count(l => l.IsVerified);
        report.Status = done == 0 ? PickReportStatus.Open
            : done < report.Lines.Count ? PickReportStatus.PartiallyVerified
            : PickReportStatus.Completed;
        report.CompletedAt = report.Status == PickReportStatus.Completed ? report.CompletedAt ?? now : null;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The lot a line's copies are in now: the one they moved into, else the one they were printed from.</summary>
    private static int CurrentLotId(PickReportLine line) => line.MovedLotId ?? line.LotId;

    private static bool IsGone(InventoryLot lot) => lot.Quantity <= 0 || lot.IsTraded || lot.IsMissing;

    private sealed record LocationInfo(string Name, int SiteId);

    private static Dictionary<int, LocationInfo> Locations(OmniCardDbContext ctx, IEnumerable<int?> ids) =>
        InventoryActions.Locations(ctx, ids).ToDictionary(kv => kv.Key, kv => new LocationInfo(kv.Value.Name, kv.Value.SiteId));

    private static int SiteOf(Dictionary<int, LocationInfo> locations, int? locationId) =>
        locationId is int id && locations.TryGetValue(id, out var loc) ? loc.SiteId : Site.DefaultSiteId;

    private DateOnly LocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _clock.LocalTimeZone));

    private static string? Cut(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max];

    private static PickReportDto ToDto(OmniCardDbContext ctx, PickReport report, SiteAccess access)
    {
        var lines = report.Lines.OrderBy(l => l.Position).ThenBy(l => l.Id).ToList();
        var lotIds = lines.Select(CurrentLotId).Distinct().ToList();
        var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id))
            .Select(l => new { l.Id, l.LocationId, l.Section, l.Quantity, l.IsTraded, l.IsMissing }).ToList()
            .ToDictionary(l => l.Id);
        var locations = Locations(ctx, lots.Values.Select(l => l.LocationId));
        var sites = InventoryActions.SiteNames(ctx);

        var dtos = lines.Select(line =>
        {
            var lot = lots.GetValueOrDefault(CurrentLotId(line));
            var gone = lot is null || lot.Quantity <= 0 || lot.IsTraded || lot.IsMissing;
            var location = !gone && lot!.LocationId is int lid && locations.TryGetValue(lid, out var loc) ? loc : null;
            var state = gone ? "gone" : lot!.LocationId == line.SourceLocationId ? "atSource" : "moved";
            var siteNow = gone ? line.SourceSiteId : location?.SiteId ?? Site.DefaultSiteId;
            return new PickReportLineDto(
                line.Id, line.Position, line.LotId, line.ProductId, line.Category.ToString(), line.Game?.ToString() ?? "", line.ProductName,
                line.SetCode, line.CollectorNumber, line.Condition, line.Foil, line.Quantity, line.DaysAging,
                line.SourceLocationId, line.SourceLocationName, line.SourceSection, line.SourcePage, line.SourceSlot,
                sites.GetValueOrDefault(line.SourceSiteId),
                state, gone ? null : lot!.LocationId, location?.Name, gone ? null : lot!.Section, gone ? 0 : lot!.Quantity,
                line.Outcome.ToString(), line.IsVerified, line.DestinationLocationId, line.DestinationLocationName, line.DestinationSection,
                line.MovedQuantity, line.VerifiedAt.AsUtc(), line.VerifiedByName, access.CanWrite(siteNow));
        }).ToList();

        return new PickReportDto(report.Id, report.Code, report.Status.ToString(), report.CreatedAt.AsUtc(), report.CreatedByName,
            report.SiteId is int s ? sites.GetValueOrDefault(s) : null, report.Note, report.CompletedAt.AsUtc(), dtos);
    }
}

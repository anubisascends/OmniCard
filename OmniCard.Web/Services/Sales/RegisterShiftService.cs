using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Reports;

using OmniCard.Web.Services.Staff;
using OmniCard.Shared.Security;

namespace OmniCard.Web.Services.Sales;

/// <summary>
/// A site's register (Sales ▸ Counter): a shift is opened with a cash float and closed with a blind count of the
/// drawer. A site has at most one open shift. Every payment on an order of the site taken while it is open is
/// stamped with it (<see cref="Stamp"/>: counter checkout, order payments, refunds), so the drawer's expected cash
/// = float + the shift's cash payments (net of change; refunds are negative) + cash paid in − payouts − drops.
/// Closing stores the expected and counted cash, so a Z report never changes afterwards.
/// </summary>
public sealed class RegisterShiftService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SalesReportService reports,
    IReceiptService receipts,
    TimeProvider? clock = null)
{
    public const decimal MaxAmount = 1_000_000m;

    /// <summary>Held while a shift opens or closes and while a payment is stamped (innermost lock: taken inside the
    /// checkout, store credit and gift card locks), so no payment lands on a shift as it closes.</summary>
    private static readonly object Gate = new();

    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>Runs <paramref name="write"/> (which stamps and saves payments) under the register lock.</summary>
    public static T Locked<T>(Func<T> write)
    {
        lock (Gate)
            return write();
    }

    /// <summary>The site's open shift, if any.</summary>
    public static int? OpenShiftId(OmniCardDbContext ctx, int siteId) =>
        ctx.RegisterShifts.AsNoTracking().Where(r => r.SiteId == siteId && r.ClosedAt == null)
            .OrderBy(r => r.Id).Select(r => (int?)r.Id).FirstOrDefault();

    /// <summary>The shift a payment taken now at <paramref name="siteId"/> belongs to. Call inside <see cref="Locked"/>.</summary>
    public static int? Stamp(OmniCardDbContext ctx, int siteId) => OpenShiftId(ctx, siteId);

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    public RegisterShiftDto? Current(int siteId, bool showExpected)
    {
        using var ctx = dbFactory.CreateDbContext();
        var shift = ctx.RegisterShifts.AsNoTracking().Where(r => r.SiteId == siteId && r.ClosedAt == null).OrderBy(r => r.Id).FirstOrDefault();
        return shift is null ? null : ToDto(ctx, shift, showExpected);
    }

    /// <summary>Shifts opened in the range (newest first) at the sites (null = all).</summary>
    public IReadOnlyList<RegisterShiftDto> List(IReadOnlyCollection<int>? siteIds, DateOnly from, DateOnly to, bool showExpected)
    {
        var (fromUtc, toUtc) = reports.Range(from, to);
        using var ctx = dbFactory.CreateDbContext();
        var shifts = ctx.RegisterShifts.AsNoTracking()
            .Where(r => r.OpenedAt >= fromUtc && r.OpenedAt < toUtc)
            .OrderByDescending(r => r.OpenedAt).ToList()
            .Where(r => siteIds is null || siteIds.Contains(r.SiteId))
            .ToList();
        return shifts.Select(s => ToDto(ctx, s, showExpected)).ToList();
    }

    public RegisterShift? Find(int id)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.RegisterShifts.AsNoTracking().FirstOrDefault(r => r.Id == id);
    }

    /// <summary>The shift's X report (while open) or Z report (closed).</summary>
    public RegisterShiftReportDto Report(int id, bool showExpected)
    {
        using var ctx = dbFactory.CreateDbContext();
        var shift = ctx.RegisterShifts.AsNoTracking().Include(r => r.Movements).FirstOrDefault(r => r.Id == id)
                    ?? throw new CheckoutException(404, "Shift not found.");
        return Report(ctx, shift, showExpected);
    }

    private RegisterShiftReportDto Report(OmniCardDbContext ctx, RegisterShift shift, bool showExpected)
    {
        // The site's counter sales and returns while the shift was open.
        var facts = reports.Facts(ctx, shift.OpenedAt, shift.ClosedAt ?? Now.AddTicks(1), [shift.SiteId])
            .Where(f => f.Channel == nameof(SalesChannel.Counter))
            .ToList();
        static decimal R(decimal v) => CheckoutMath.Round(v);
        var gross = R(facts.Sum(f => f.Gross));
        var discounts = R(facts.Sum(f => f.Discounts));
        var returns = R(facts.Sum(f => f.Returns));

        var payments = ctx.OrderPayments.AsNoTracking().Where(p => p.ShiftId == shift.Id).ToList();
        var tenders = payments.GroupBy(p => p.Tender).OrderBy(g => g.Key).Select(g =>
        {
            var taken = g.Where(p => p.Amount > 0m).Sum(p => p.Amount);
            var refunded = -g.Where(p => p.Amount < 0m).Sum(p => p.Amount);
            return new ShiftTenderDto(g.Key.ToString(), g.Count(p => p.Amount > 0m), taken, refunded, taken - refunded);
        }).ToList();
        var cash = payments.Where(p => p.Tender == PaymentTender.Cash).ToList();
        var movements = shift.Movements.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToList();
        var show = showExpected || shift.ClosedAt is not null;

        return new RegisterShiftReportDto(
            ToDto(ctx, shift, showExpected),
            facts.Sum(f => f.Items), gross, discounts, returns, gross - discounts - returns, R(facts.Sum(f => f.Tax)),
            R(facts.Sum(f => f.GiftCards)),
            tenders,
            movements.Select(m => new CashMovementDto(m.Id, m.Type.ToString(), m.Amount, m.Reason, m.CreatedAt.AsUtc(), m.CreatedByName)).ToList(),
            show ? cash.Where(p => p.Amount > 0m).Sum(p => p.Amount) : null,
            show ? -cash.Where(p => p.Amount < 0m).Sum(p => p.Amount) : null,
            movements.Where(m => m.Type == CashMovementType.PaidIn).Sum(m => m.Amount),
            movements.Where(m => m.Type != CashMovementType.PaidIn).Sum(m => m.Amount),
            show ? shift.ExpectedCash ?? ExpectedCash(ctx, shift) : null);
    }

    /// <summary>What the drawer should hold now: float + cash payments (net of change and refunds) + movements.</summary>
    public static decimal ExpectedCash(OmniCardDbContext ctx, RegisterShift shift)
    {
        var cash = ctx.OrderPayments.AsNoTracking()
            .Where(p => p.ShiftId == shift.Id && p.Tender == PaymentTender.Cash)
            .Select(p => p.Amount).AsEnumerable().Sum();
        var moved = ctx.CashMovements.AsNoTracking().Where(m => m.ShiftId == shift.Id).AsEnumerable().Sum(m => m.SignedAmount);
        return CheckoutMath.Round(shift.OpeningFloat + cash + moved);
    }

    private static RegisterShiftDto ToDto(OmniCardDbContext ctx, RegisterShift shift, bool showExpected)
    {
        var siteName = ctx.Sites.AsNoTracking().Where(s => s.Id == shift.SiteId).Select(s => s.Name).FirstOrDefault() ?? $"#{shift.SiteId}";
        var sales = ctx.OrderPayments.AsNoTracking()
            .Where(p => p.ShiftId == shift.Id && p.ReturnId == null && p.Amount > 0m)
            .Select(p => p.OrderId).Distinct().Count();
        decimal? expected = shift.ClosedAt is not null ? shift.ExpectedCash
            : showExpected ? ExpectedCash(ctx, shift) : null;
        return new RegisterShiftDto(shift.Id, shift.SiteId, siteName, shift.OpenedAt.AsUtc(), shift.OpenedByName, shift.OpeningFloat,
            shift.ClosedAt.AsUtc(), shift.ClosedByName, shift.CountedCash, expected,
            shift.CountedCash is decimal counted && shift.ExpectedCash is decimal exp ? counted - exp : null,
            shift.Notes, sales);
    }

    // ── Writing ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Opens the site's register with <paramref name="openingFloat"/> in the drawer.</summary>
    /// <exception cref="CheckoutException">409 when it's already open; 400 for a bad amount.</exception>
    public RegisterShiftDto Open(int siteId, decimal openingFloat, int? userId, string userName)
    {
        openingFloat = Amount(openingFloat, allowZero: true);
        return Locked(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            if (!ctx.Sites.Any(s => s.Id == siteId))
                throw new CheckoutException(404, "Site not found.");
            if (OpenShiftId(ctx, siteId) is not null)
                throw new CheckoutException(409, "The register is already open at this site.");
            var shift = new RegisterShift
            {
                SiteId = siteId, OpenedAt = Now, OpenedByUserId = userId, OpenedByName = userName, OpeningFloat = openingFloat,
            };
            ctx.RegisterShifts.Add(shift);
            ctx.SaveChanges();
            return ToDto(ctx, shift, showExpected: false);
        });
    }

    /// <summary>Records cash paid in or taken out of an open shift's drawer.</summary>
    public CashMovementDto AddMovement(int shiftId, string typeName, decimal amount, string? reason, int? userId, string userName)
    {
        if (!Enum.TryParse<CashMovementType>(typeName, ignoreCase: true, out var type) || !Enum.IsDefined(type))
            throw new CheckoutException(400, $"Unknown cash movement '{typeName}'.");
        amount = Amount(amount, allowZero: false);
        reason = Trim(reason, CashMovement.MaxReasonLength);
        if (type == CashMovementType.Payout && reason is null)
            throw new CheckoutException(400, "Say what the payout was for.");
        return Locked(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            var shift = ctx.RegisterShifts.FirstOrDefault(r => r.Id == shiftId)
                        ?? throw new CheckoutException(404, "Shift not found.");
            if (shift.ClosedAt is not null)
                throw new CheckoutException(409, "This shift is closed.");
            var movement = new CashMovement
            {
                ShiftId = shift.Id, Type = type, Amount = amount, Reason = reason, CreatedAt = Now,
                CreatedByUserId = userId, CreatedByName = userName,
            };
            ctx.CashMovements.Add(movement);
            AuditLog.Add(ctx, AuditKinds.CashMovement, AuditActor.Of(userId, userName),
                $"{type} of {amount:0.00} on the register (shift #{shift.Id}).",
                siteId: shift.SiteId, amount: movement.SignedAmount, reason: reason,
                details: new { shiftId = shift.Id, type = type.ToString(), amount }, at: movement.CreatedAt);
            ctx.SaveChanges();
            return new CashMovementDto(movement.Id, movement.Type.ToString(), movement.Amount, movement.Reason, movement.CreatedAt.AsUtc(), movement.CreatedByName);
        });
    }

    /// <summary>Closes the shift with the cash counted in the drawer, storing what was expected. Returns the Z report.</summary>
    public RegisterShiftReportDto Close(int shiftId, decimal countedCash, string? notes, int? userId, string userName)
    {
        countedCash = Amount(countedCash, allowZero: true);
        notes = Trim(notes, RegisterShift.MaxNotesLength);
        return Locked(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            var shift = ctx.RegisterShifts.Include(r => r.Movements).FirstOrDefault(r => r.Id == shiftId)
                        ?? throw new CheckoutException(404, "Shift not found.");
            if (shift.ClosedAt is not null)
                throw new CheckoutException(409, "This shift is already closed.");
            shift.ExpectedCash = ExpectedCash(ctx, shift);
            shift.CountedCash = countedCash;
            shift.ClosedAt = Now;
            shift.ClosedByUserId = userId;
            shift.ClosedByName = userName;
            shift.Notes = notes;
            var overShort = countedCash - shift.ExpectedCash.Value;
            AuditLog.Add(ctx, AuditKinds.RegisterClose, AuditActor.Of(userId, userName),
                overShort == 0m
                    ? $"Register closed (shift #{shift.Id}): {countedCash:0.00} counted, as expected."
                    : $"Register closed (shift #{shift.Id}): {countedCash:0.00} counted, {shift.ExpectedCash:0.00} expected, {(overShort > 0 ? "over" : "short")} {Math.Abs(overShort):0.00}.",
                siteId: shift.SiteId, amount: overShort, reason: notes,
                details: new { shiftId = shift.Id, expected = shift.ExpectedCash, counted = countedCash, overShort }, at: shift.ClosedAt);
            ctx.SaveChanges();
            return Report(ctx, shift, showExpected: true);
        });
    }

    // ── Printing ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The X/Z report as a roll slip. Times print in the server's time zone.</summary>
    public SlipDocument Slip(int id, bool showExpected)
    {
        var report = Report(id, showExpected);
        var s = report.Shift;
        var closed = s.ClosedAt is not null;
        var slip = receipts.NewSlip(closed ? "Z REPORT" : "X REPORT");
        var zone = (clock ?? TimeProvider.System).LocalTimeZone;
        string When(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone)
            .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        static string Money(decimal v) => CheckoutMath.Round(v).ToString("0.00", CultureInfo.InvariantCulture);
        static string Less(decimal v) => v == 0m ? Money(0m) : "-" + Money(v);

        slip.Info.Add($"Shift #{s.Id} · {s.SiteName}");
        slip.Info.Add($"Opened {When(s.OpenedAt)} by {s.OpenedByName}");
        if (closed) slip.Info.Add($"Closed {When(s.ClosedAt!.Value)} by {s.ClosedByName}");
        else slip.Info.Add($"Printed {When(Now)} (still open)");

        var sales = new SlipSection
        {
            Heading = "Sales",
            Rows =
            [
                new("Sales", s.Sales.ToString(CultureInfo.InvariantCulture)),
                new("Items", report.Items.ToString(CultureInfo.InvariantCulture)),
                new("Gross", Money(report.Gross)),
                new("Discounts", Less(report.Discounts)),
                new("Returns", Less(report.Returns)),
                new("Net sales", Money(report.NetSales), Bold: true),
                new("Tax", Money(report.Tax)),
            ],
        };
        if (report.GiftCardsSold != 0m) sales.Rows.Add(new("Gift cards sold", Money(report.GiftCardsSold)));
        slip.Sections.Add(sales);
        slip.Sections.Add(new SlipSection
        {
            Heading = "Payments",
            Rows = report.Tenders.Count == 0
                ? [new("None", "")]
                : report.Tenders.SelectMany(t => t.Refunded != 0m
                    ? new SlipRow[] { new(Tender(t.Tender), Money(t.Taken)), new($"{Tender(t.Tender)} refunds", Less(t.Refunded)) }
                    : [new(Tender(t.Tender), Money(t.Taken))]).ToList(),
        });

        var cash = new SlipSection { Heading = "Cash drawer" };
        cash.Rows.Add(new("Opening float", Money(s.OpeningFloat)));
        if (report.CashSales is decimal cashSales) cash.Rows.Add(new("Cash taken", Money(cashSales)));
        if (report.CashRefunds is decimal cashRefunds && cashRefunds != 0m) cash.Rows.Add(new("Cash refunds", Less(cashRefunds)));
        if (report.PaidIn != 0m) cash.Rows.Add(new("Paid in", Money(report.PaidIn)));
        if (report.PaidOut != 0m) cash.Rows.Add(new("Payouts and drops", Less(report.PaidOut)));
        if (report.ExpectedCash is decimal expected) cash.Rows.Add(new("Expected", Money(expected), Bold: true));
        if (s.CountedCash is decimal counted) cash.Rows.Add(new("Counted", Money(counted), Bold: true));
        if (s.OverShort is decimal overShort)
            cash.Rows.Add(new(overShort >= 0m ? "Over" : "Short", Money(Math.Abs(overShort)), Bold: true));
        slip.Sections.Add(cash);

        if (report.Movements.Count > 0)
            slip.Sections.Add(new SlipSection
            {
                Heading = "Cash in and out",
                Rows = report.Movements.Select(m => new SlipRow(
                    $"{When(m.CreatedAt)[11..]} {MovementName(m.Type)}{(string.IsNullOrWhiteSpace(m.Reason) ? "" : $": {m.Reason}")}",
                    (m.Type == nameof(CashMovementType.PaidIn) ? "" : "-") + Money(m.Amount))).ToList(),
            });
        if (!string.IsNullOrWhiteSpace(s.Notes)) slip.Footer = s.Notes;
        return slip;
    }

    private static string Tender(string tender) =>
        Enum.TryParse<PaymentTender>(tender, out var t) ? ReceiptService.TenderDisplay(t) : tender;

    private static string MovementName(string type) => type switch
    {
        nameof(CashMovementType.PaidIn) => "Paid in",
        nameof(CashMovementType.Drop) => "Drop",
        _ => "Payout",
    };

    private static decimal Amount(decimal value, bool allowZero)
    {
        value = CheckoutMath.Round(value);
        if (value < 0m || (!allowZero && value == 0m) || value > MaxAmount)
            throw new CheckoutException(400, allowZero ? "Enter an amount of 0 or more." : "Enter an amount more than 0.");
        return value;
    }

    private static string? Trim(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        return text.Length > max ? text[..max] : text;
    }
}

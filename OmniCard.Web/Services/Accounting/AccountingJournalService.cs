using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Accounting;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Accounting;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.Accounting;

/// <summary>An export that can't go ahead as asked: a 409. <see cref="NeedsConfirm"/>: it can once the user confirms
/// exporting days again.</summary>
public sealed class AccountingExportException(string message, bool needsConfirm = false) : Exception(message)
{
    public bool NeedsConfirm { get; } = needsConfirm;
}

/// <summary>
/// Reports ▸ Accounting export: what happened between two days as balanced journal entries. Sales and returns come from
/// <see cref="SalesReportService.Facts"/> (so the journal agrees with the sales reports); payments, store credit, gift
/// cards, intakes, deliveries, write-offs and register counts from their own records. A sale and its payments can fall
/// on different days, so both go through <see cref="AccountingAccount.CustomerDeposits"/> (a marketplace's through its
/// clearing account), which a sale paid on the spot leaves at zero. Store credit and gift card liabilities come only from their
/// ledgers, so they always equal the balances customers hold.
/// </summary>
public sealed class AccountingJournalService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SalesReportService reports,
    IFinancialReportPdfExporter pdf,
    TimeProvider? clock = null)
{
    /// <summary>Held while an export checks for days exported before and records itself.</summary>
    private static readonly object Gate = new();

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    private sealed record Journal(
        DateOnly From, DateOnly To, AccountingGranularity Granularity, AccountingExportFormat Format, AccountingChart Chart,
        IReadOnlyList<JournalEntry> Entries, IReadOnlyList<AccountingExportBatch> Overlaps, int SkippedDays,
        IReadOnlyList<AccountingAccount> Unmapped, bool Balanced)
    {
        public decimal Debits => Entries.Sum(e => e.Debits);
        public decimal Credits => Entries.Sum(e => e.Credits);
        public int RowCount => Entries.Sum(e => e.Lines.Count);
    }

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    /// <exception cref="ReportRequestException">Bad dates, granularity or format.</exception>
    public AccountingJournalPreviewDto Preview(AccountingJournalRequest request, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var journal = Build(ctx, request, siteIds);
        var sites = SiteNames(ctx);
        var (fromUtc, toUtc) = reports.Range(request.From, request.To);

        bool InScope(int site) => siteIds is null || siteIds.Contains(site);
        var open = ctx.RegisterShifts.AsNoTracking().Where(s => s.ClosedAt == null && s.OpenedAt < toUtc).OrderBy(s => s.Id).ToList()
            .Where(s => InScope(s.SiteId))
            .Select(s => new AccountingOpenShiftDto(s.Id, sites.GetValueOrDefault(s.SiteId) ?? $"#{s.SiteId}", s.OpenedAt.AsUtc(), s.OpenedByName))
            .ToList();
        // Money on orders that aren't finished: it sits in customer deposits until they are.
        var partial = (from p in ctx.OrderPayments.AsNoTracking()
                       join o in ctx.Orders.AsNoTracking() on p.OrderId equals o.Id
                       where (o.Status == OrderStatus.Created || o.Status == OrderStatus.Packed) && p.CreatedAt < toUtc
                       select new { p.OrderId, p.Amount, p.CreatedAt, o.SiteId }).ToList()
            .Where(p => InScope(p.SiteId))
            .GroupBy(p => p.OrderId)
            .Where(g => g.Any(p => p.CreatedAt >= fromUtc))
            .Select(g => g.Sum(p => p.Amount)).Where(a => a != 0m).ToList();

        return new AccountingJournalPreviewDto(
            journal.Entries.Select(e => new AccountingJournalEntryDto(e.Number, e.Date, e.From, e.ShiftId, e.Debits, e.Credits,
                e.Lines.Select(l => new AccountingJournalLineDto(l.Account.ToString(), journal.Chart.NameOf(l.Account),
                    journal.Chart.CodeOf(l.Account), journal.Chart.DepartmentName(l.DepartmentId), l.Debit, l.Credit)).ToList())).ToList(),
            journal.Debits, journal.Credits, journal.Balanced, journal.RowCount,
            journal.Unmapped.Select(a => AccountingAccounts.Info(a).DefaultName).ToList(),
            journal.Overlaps.Select(b => ToDto(b, sites)).ToList(), journal.SkippedDays,
            open, partial.Count, partial.Sum(), request.To >= Today);
    }

    /// <summary>Exports made before that covered any of the sites, newest first.</summary>
    public IReadOnlyList<AccountingExportBatchDto> Batches(IReadOnlyCollection<int>? siteIds, int take = 100)
    {
        using var ctx = dbFactory.CreateDbContext();
        var sites = SiteNames(ctx);
        return ctx.AccountingExportBatches.AsNoTracking().OrderByDescending(b => b.Id).ToList()
            .Where(b => b.CoversAny(siteIds)).Take(take).Select(b => ToDto(b, sites)).ToList();
    }

    /// <summary>The journal as a PDF to read or file. Doesn't count as an export.</summary>
    public byte[] Pdf(AccountingJournalRequest request, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var journal = Build(ctx, request, siteIds);
        FinancialPdfColumn[] columns =
            [new("Code", Width: 0.8f), new("Account", Width: 3), new("Department", Width: 2), new("Debit", true, 1.2f), new("Credit", true, 1.2f)];
        var sections = journal.Entries.Select(e => new FinancialPdfSection($"{e.Number} · {e.Date:yyyy-MM-dd}", columns,
            e.Lines.Select(l => (IReadOnlyList<string>)
                [journal.Chart.CodeOf(l.Account) ?? "", journal.Chart.NameOf(l.Account), journal.Chart.DepartmentName(l.DepartmentId) ?? "",
                    l.Debit == 0m ? "" : Money(l.Debit), l.Credit == 0m ? "" : Money(l.Credit)])
                .Append(["", "Total", "", Money(e.Debits), Money(e.Credits)]).ToList(), TotalRow: true)).ToList();
        if (sections.Count == 0) sections.Add(new FinancialPdfSection("Nothing to post in these dates.", [], []));
        return pdf.Export(new FinancialReportPdf("Accounting journal", $"{request.From:yyyy-MM-dd} to {request.To:yyyy-MM-dd}",
            Scope(ctx, siteIds), _clock.GetLocalNow().DateTime, sections));
    }

    // ── Exporting ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Makes the import file and records that these days were exported.</summary>
    /// <exception cref="AccountingExportException">Nothing to export, an account isn't mapped, or days were exported
    /// before and the request doesn't confirm it.</exception>
    public (string Csv, string FileName) Export(AccountingJournalRequest request, IReadOnlyCollection<int>? siteIds, int? userId, string userName)
    {
        lock (Gate)
        {
            using var ctx = dbFactory.CreateDbContext();
            var journal = Build(ctx, request, siteIds);
            if (journal.Entries.Count == 0)
                throw new AccountingExportException("There's nothing to export in these dates.");
            if (!journal.Balanced)
                throw new AccountingExportException("The journal doesn't balance, so it can't be exported.");
            if (journal.Unmapped.Count > 0)
                throw new AccountingExportException(
                    $"Set the account {(journal.Format == AccountingExportFormat.Xero ? "code" : "name")} of these first: " +
                    string.Join(", ", journal.Unmapped.Select(a => AccountingAccounts.Info(a).DefaultName)) + ".");
            if (journal.Overlaps.Count > 0 && !request.UnexportedOnly && !request.ConfirmReExport)
                throw new AccountingExportException("Some of these dates were exported before.", needsConfirm: true);

            var csv = JournalCsv.Write(journal.Format, journal.Entries.SelectMany(e => e.Lines.Select(l =>
            {
                var department = journal.Chart.DepartmentName(l.DepartmentId) ?? "";
                var memo = Describe(e) + (department.Length > 0 ? $" · {department}" : "");
                return new JournalCsvRow(e.Number, e.Date, journal.Granularity.ToString(), journal.Chart.NameOf(l.Account),
                    journal.Chart.CodeOf(l.Account) ?? "", department, l.Amount, memo);
            })));
            ctx.AccountingExportBatches.Add(new AccountingExportBatch
            {
                StartDate = journal.From, EndDate = journal.To, SiteIds = AccountingExportBatch.SiteKey(siteIds),
                Format = journal.Format, Granularity = journal.Granularity,
                TotalDebits = journal.Debits, TotalCredits = journal.Credits, RowCount = journal.RowCount,
                IsReExport = journal.Overlaps.Count > 0 && !request.UnexportedOnly,
                ExportedByUserId = userId, ExportedByName = userName, ExportedAt = _clock.GetUtcNow().UtcDateTime,
            });
            ctx.SaveChanges();
            return (csv, $"journal-{journal.Format.ToString().ToLowerInvariant()}-{journal.From:yyyy-MM-dd}-to-{journal.To:yyyy-MM-dd}.csv");
        }
    }

    private static string Describe(JournalEntry e) =>
        e.ShiftId is int shift ? $"OmniCard {e.Date:yyyy-MM-dd}, register shift #{shift}"
        : e.From == e.Date ? $"OmniCard {e.Date:yyyy-MM-dd}"
        : $"OmniCard {e.From:yyyy-MM-dd} to {e.Date:yyyy-MM-dd}";

    // ── Building ─────────────────────────────────────────────────────────────────────────────────────

    private Journal Build(OmniCardDbContext ctx, AccountingJournalRequest request, IReadOnlyCollection<int>? siteIds)
    {
        var granularity = Parse(request.Granularity, AccountingGranularity.Daily, "grouping");
        var format = Parse(request.Format, AccountingExportFormat.QuickBooks, "format");
        reports.Range(request.From, request.To); // checks the dates
        var overlaps = ctx.AccountingExportBatches.AsNoTracking()
            .Where(b => b.StartDate <= request.To && b.EndDate >= request.From).OrderByDescending(b => b.Id).ToList()
            .Where(b => b.CoversAny(siteIds)).ToList();

        var days = Enumerable.Range(0, request.To.DayNumber - request.From.DayNumber + 1).Select(request.From.AddDays).ToList();
        var wanted = request.UnexportedOnly
            ? days.Where(d => !overlaps.Any(b => b.StartDate <= d && d <= b.EndDate)).ToHashSet()
            : days.ToHashSet();

        var chart = AccountingChartService.Load(ctx);
        var events = Events(ctx, request.From, request.To, siteIds, chart).Where(e => wanted.Contains(e.Day));
        var entries = JournalMath.Entries(events, granularity, wanted, siteIds is { Count: 1 } ? siteIds.First() : null);
        var unmapped = entries.SelectMany(e => e.Lines).Select(l => l.Account).Distinct()
            .Where(a => !chart.IsMapped(a, format)).Order().ToList();
        return new Journal(request.From, request.To, granularity, format, chart, entries, overlaps, days.Count - wanted.Count,
            unmapped, JournalMath.Balanced(entries));
    }

    /// <summary>Everything that posts between the two days at the sites (null = every site).</summary>
    internal List<JournalEvent> Events(OmniCardDbContext ctx, DateOnly from, DateOnly to, IReadOnlyCollection<int>? siteIds, AccountingChart chart)
    {
        var (fromUtc, toUtc) = reports.Range(from, to);
        bool InScope(int site) => siteIds is null || siteIds.Contains(site);
        var events = new List<JournalEvent>();

        var shifts = ctx.RegisterShifts.AsNoTracking()
            .Where(s => s.OpenedAt < toUtc && (s.ClosedAt == null || s.ClosedAt >= fromUtc)).ToList()
            .Where(s => InScope(s.SiteId)).ToList();
        int? ShiftAt(int site, DateTime at) =>
            shifts.FirstOrDefault(s => s.SiteId == site && s.OpenedAt <= at && (s.ClosedAt is null || at < s.ClosedAt))?.Id;
        void Add(DateTime at, int? shift, params IEnumerable<Posting> postings)
        {
            var e = JournalMath.Event(reports.LocalDate(at), shift, postings);
            if (e.Postings.Count > 0) events.Add(e);
        }
        // An amount moved from one account to another.
        void Move(DateTime at, int? shift, decimal amount, AccountingAccount debit, AccountingAccount credit, int? department = null)
        {
            amount = CheckoutMath.Round(amount);
            if (amount != 0m) Add(at, shift, new Posting(debit, amount, department), new Posting(credit, -amount));
        }

        // Sales and returns.
        var facts = reports.Facts(ctx, fromUtc, toUtc, siteIds);
        var labels = EbayLabelCosts(ctx, facts);
        foreach (var g in facts.GroupBy(f => (f.OrderId, f.ReturnId, Orphan: f.OrderId is null ? f.At : default, Day: reports.LocalDate(f.At),
                     f.SiteId, Shift: ShiftAt(f.SiteId, f.At))))
        {
            var at = g.First().At;
            var marketplace = IsMarketplace(g.First().Channel);
            var owed = marketplace ? AccountingAccount.MarketplaceClearing : AccountingAccount.CustomerDeposits;
            var postings = new List<Posting>();
            foreach (var f in g)
            {
                var sales = chart.SalesAccount(f.DepartmentId);
                // Money owed to a consignor is posted net: it was never the store's to discount.
                var liability = AccountingAccounts.Info(sales).Type == AccountingAccountType.Liability;
                postings.Add(new Posting(sales, -f.Gross, f.DepartmentId));
                postings.Add(new Posting(liability ? sales : AccountingAccount.SalesDiscounts, f.Discounts, f.DepartmentId));
                postings.Add(new Posting(liability ? sales : AccountingAccount.SalesReturns, f.Returns, f.DepartmentId));
                postings.Add(new Posting(AccountingAccount.ShippingCollected, -f.Shipping));
                // A marketplace's tax never reaches the store.
                var tax = marketplace ? 0m : f.Tax;
                postings.Add(new Posting(AccountingAccount.SalesTaxPayable, -tax));
                postings.Add(new Posting(owed, f.Gross - f.Discounts - f.Returns + f.Shipping + tax));
            }
            Add(at, g.Key.Shift, postings);

            foreach (var d in g.GroupBy(f => f.DepartmentId))
                Move(at, g.Key.Shift, d.Sum(f => f.Cost), AccountingAccount.CostOfGoodsSold, AccountingAccount.InventoryAsset, d.Key);
            Move(at, g.Key.Shift, g.Sum(f => f.Fees), AccountingAccount.MarketplaceFees,
                marketplace ? AccountingAccount.MarketplaceClearing : AccountingAccount.CardClearing);
            if (g.Any(f => f.OrderLevel) && g.Key.OrderId is int labelled)
                Move(at, g.Key.Shift, labels.GetValueOrDefault(labelled), AccountingAccount.ShippingExpense, AccountingAccount.MarketplaceClearing);
        }

        // Payments and refunds. Store credit and gift cards come from their ledgers below.
        var payments = (from p in ctx.OrderPayments.AsNoTracking()
                        join o in ctx.Orders.AsNoTracking() on p.OrderId equals o.Id
                        where p.CreatedAt >= fromUtc && p.CreatedAt < toUtc
                              && p.Tender != PaymentTender.StoreCredit && p.Tender != PaymentTender.GiftCard
                        select new { p.Tender, p.Amount, p.CreatedAt, p.ShiftId, o.SiteId, o.Channel }).ToList()
            .Where(p => InScope(p.SiteId));
        foreach (var p in payments)
        {
            var marketplace = IsMarketplace(p.Channel.ToString());
            Move(p.CreatedAt, p.ShiftId ?? ShiftAt(p.SiteId, p.CreatedAt), p.Amount, p.Tender switch
            {
                PaymentTender.Cash or PaymentTender.Check => AccountingAccount.CashDrawer,
                PaymentTender.Card => AccountingAccount.CardClearing,
                // Points were never money: using them is a discount.
                PaymentTender.RewardPoints => AccountingAccount.SalesDiscounts,
                _ => marketplace ? AccountingAccount.MarketplaceClearing : AccountingAccount.OtherPayments,
            }, marketplace ? AccountingAccount.MarketplaceClearing : AccountingAccount.CustomerDeposits);
        }

        // The store credit and gift card ledgers.
        var credits = ctx.StoreCreditEntries.AsNoTracking().Where(e => e.CreatedAt >= fromUtc && e.CreatedAt < toUtc).ToList();
        var cards = ctx.GiftCardEntries.AsNoTracking().Where(e => e.CreatedAt >= fromUtc && e.CreatedAt < toUtc).ToList();
        var orderIds = credits.Select(e => e.OrderId).Concat(cards.Select(e => e.OrderId)).OfType<int>().Distinct().ToList();
        var orders = ctx.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => new { o.Id, o.SiteId, o.Channel })
            .ToList().ToDictionary(o => o.Id);
        var intakeIds = credits.Select(e => e.IntakeId).OfType<int>().Distinct().ToList();
        var intakeSites = ctx.Intakes.AsNoTracking().Where(i => intakeIds.Contains(i.Id)).Select(i => new { i.Id, i.SiteId })
            .ToList().ToDictionary(i => i.Id, i => i.SiteId);
        void Ledger(DateTime at, decimal amount, AccountingAccount liability, int? orderId, int? intakeId, AccountingAccount otherwise)
        {
            var order = orderId is int id ? orders.GetValueOrDefault(id) : null;
            var site = order?.SiteId ?? (intakeId is int i && intakeSites.TryGetValue(i, out var s) ? s : Site.DefaultSiteId);
            if (!InScope(site)) return;
            var other = orderId is null ? otherwise
                : order is not null && IsMarketplace(order.Channel.ToString()) ? AccountingAccount.MarketplaceClearing
                : AccountingAccount.CustomerDeposits;
            Move(at, ShiftAt(site, at), amount, other, liability);
        }
        foreach (var e in credits)
            Ledger(e.CreatedAt, e.Amount, AccountingAccount.StoreCreditLiability, e.OrderId, e.IntakeId, e.Type switch
            {
                _ when e.IntakeId is not null => AccountingAccount.InventoryAsset,
                StoreCreditType.TradeInBuylist => AccountingAccount.InventoryAsset,
                StoreCreditType.ReturnRefund => AccountingAccount.SalesReturns,
                _ => AccountingAccount.CreditAdjustments,
            });
        foreach (var e in cards)
            Ledger(e.CreatedAt, e.Amount, AccountingAccount.GiftCardLiability, e.OrderId, null, AccountingAccount.CreditAdjustments);

        // Cards bought for cash. The cash comes from the safe account: a payout from the drawer puts it there.
        foreach (var i in ctx.Intakes.AsNoTracking().Where(i => i.CreatedAt >= fromUtc && i.CreatedAt < toUtc && i.CashPaid != 0m)
                     .Select(i => new { i.CreatedAt, i.SiteId, i.CashPaid }).ToList().Where(i => InScope(i.SiteId)))
            Move(i.CreatedAt, ShiftAt(i.SiteId, i.CreatedAt), i.CashPaid, AccountingAccount.InventoryAsset, AccountingAccount.SafeCash);

        // Deliveries of purchase orders, at landed cost.
        var receipts = (from r in ctx.PurchaseReceipts.AsNoTracking()
                        join o in ctx.PurchaseOrders.AsNoTracking() on r.PurchaseOrderId equals o.Id
                        where r.ReceivedAt >= fromUtc && r.ReceivedAt < toUtc
                        select new { r.ReceivedAt, r.Quantity, r.LandedUnitCost, o.SiteId }).ToList();
        foreach (var r in receipts.Where(r => InScope(r.SiteId)))
            Move(r.ReceivedAt, ShiftAt(r.SiteId, r.ReceivedAt), r.Quantity * r.LandedUnitCost, AccountingAccount.InventoryAsset, AccountingAccount.InventoryNotBilled);

        // Write-offs when they happened; a voided one comes back when it was voided, so earlier entries don't change.
        var writeOffs = ctx.InventoryWriteOffs.AsNoTracking()
            .Where(w => (w.OccurredAt >= fromUtc && w.OccurredAt < toUtc) || (w.VoidedAt != null && w.VoidedAt >= fromUtc && w.VoidedAt < toUtc))
            .Select(w => new { w.OccurredAt, w.VoidedAt, w.SiteId, w.Quantity, w.UnitCost }).ToList();
        foreach (var w in writeOffs.Where(w => InScope(w.SiteId)))
        {
            var cost = w.Quantity * (w.UnitCost ?? 0m);
            if (w.OccurredAt >= fromUtc && w.OccurredAt < toUtc)
                Move(w.OccurredAt, ShiftAt(w.SiteId, w.OccurredAt), cost, AccountingAccount.Shrinkage, AccountingAccount.InventoryAsset);
            if (w.VoidedAt is DateTime voided && voided >= fromUtc && voided < toUtc)
                Move(voided, ShiftAt(w.SiteId, voided), -cost, AccountingAccount.Shrinkage, AccountingAccount.InventoryAsset);
        }

        // Cash into and out of the drawer, and what each count found over (+) or short (−).
        var shiftSites = shifts.ToDictionary(s => s.Id, s => s.SiteId);
        var shiftIds = shiftSites.Keys.ToList();
        foreach (var m in ctx.CashMovements.AsNoTracking()
                     .Where(m => shiftIds.Contains(m.ShiftId) && m.CreatedAt >= fromUtc && m.CreatedAt < toUtc).ToList())
            Move(m.CreatedAt, m.ShiftId, m.SignedAmount, AccountingAccount.CashDrawer, AccountingAccount.SafeCash);
        foreach (var s in shifts.Where(s => s.ClosedAt >= fromUtc && s.ClosedAt < toUtc && s.CountedCash is not null && s.ExpectedCash is not null))
            Move(s.ClosedAt!.Value, s.Id, s.CountedCash!.Value - s.ExpectedCash!.Value, AccountingAccount.CashDrawer, AccountingAccount.CashOverShort);

        return events;
    }

    /// <summary>Whether the marketplace takes the buyer's money and remits the tax. A sale with no order is an old eBay one.</summary>
    internal static bool IsMarketplace(string? channel) =>
        channel is null or nameof(SalesChannel.Ebay) or nameof(SalesChannel.TcgPlayer) or nameof(SalesChannel.CardNexus);

    /// <summary>Labels bought on eBay (taken out of its payouts), per order.</summary>
    private static Dictionary<int, decimal> EbayLabelCosts(OmniCardDbContext ctx, IEnumerable<SalesReportService.Fact> facts)
    {
        var ids = facts.Where(f => f.OrderLevel && f.Channel == nameof(SalesChannel.Ebay)).Select(f => f.OrderId).OfType<int>().Distinct().ToList();
        return ids.Count == 0 ? [] : ctx.EbayOrders.AsNoTracking()
            .Where(e => e.OrderId != null && ids.Contains(e.OrderId!.Value) && e.ShippingLabelCost != null)
            .Select(e => new { OrderId = e.OrderId!.Value, Cost = e.ShippingLabelCost!.Value }).ToList()
            .GroupBy(e => e.OrderId).ToDictionary(g => g.Key, g => g.Sum(e => e.Cost));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private DateOnly Today => reports.LocalDate(_clock.GetUtcNow().UtcDateTime);

    private static T Parse<T>(string? value, T fallback, string what) where T : struct, Enum =>
        string.IsNullOrWhiteSpace(value) ? fallback
        : Enum.TryParse<T>(value, ignoreCase: true, out var v) && Enum.IsDefined(v) ? v
        : throw new ReportRequestException($"Unknown {what} '{value}'.");

    private static string Money(decimal v) => v.ToString("#,##0.00", CultureInfo.InvariantCulture);

    private static Dictionary<int, string> SiteNames(OmniCardDbContext ctx) =>
        ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);

    /// <summary>The sites a report covers, by name (null = every site).</summary>
    internal static string Scope(OmniCardDbContext ctx, IReadOnlyCollection<int>? siteIds)
    {
        if (siteIds is null) return "All sites";
        var names = SiteNames(ctx);
        return string.Join(", ", siteIds.Order().Select(id => names.GetValueOrDefault(id) ?? $"#{id}"));
    }

    private static AccountingExportBatchDto ToDto(AccountingExportBatch b, Dictionary<int, string> sites) => new(
        b.Id, b.StartDate, b.EndDate, b.Format.ToString(), b.Granularity.ToString(),
        b.Sites()?.Select(id => sites.GetValueOrDefault(id) ?? $"#{id}").ToList(),
        b.TotalDebits, b.TotalCredits, b.RowCount, b.IsReExport, b.ExportedByName, b.ExportedAt.AsUtc());
}

using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Audit.Exporters;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Accounting;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Accounting;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;
using static OmniCard.Shared.Accounting.AccountingAccount;

namespace OmniCard.Tests.Web.Accounting;

/// <summary>Reports ▸ Accounting export and Sales tax, over the real checkout, returns, ledgers and register: every
/// entry balances, liabilities follow their ledgers, a marketplace's tax is never the store's, and dates already
/// exported ask before they go out again.</summary>
public class AccountingServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-accounting-" + Guid.NewGuid().ToString("N"));
    private readonly CheckoutService _checkout;
    private readonly ReturnService _returns;
    private readonly StoreCreditService _credit;
    private readonly GiftCardService _giftCards;
    private readonly RegisterShiftService _shifts;
    private readonly AccountingChartService _chart;
    private readonly AccountingJournalService _journal;
    private readonly SalesTaxReportService _tax;
    private readonly SiteService _sites;
    private readonly int _shelf;
    private static readonly Cashier Clerk = new(null, "clerk", CanDiscount: true, CanOverridePrice: true);
    private static readonly Returner Manager = new(null, "manager", CanRefundCounter: true);

    public AccountingServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = Db())
            ctx.Database.EnsureCreated();

        var factory = new Factory(_opts);
        var data = new DataPath(_dir);
        var settings = new CounterSettingsService(data);
        settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        _credit = new StoreCreditService(factory);
        _giftCards = new GiftCardService(factory);
        _checkout = new CheckoutService(factory, new SellableStockService(factory), settings, _credit, _giftCards,
            new ListingService(factory, new Mock<ISalesSettingsService>().Object), new FakeEbayListingService(), NullLogger<CheckoutService>.Instance);
        _returns = new ReturnService(factory, _credit, _giftCards, settings, new IntakeSettingsService(data));
        var reports = new SalesReportService(factory, []);
        _shifts = new RegisterShiftService(factory, reports, new Mock<IReceiptService>().Object);
        _chart = new AccountingChartService(factory);
        var pdf = new FinancialReportPdfExporter();
        _journal = new AccountingJournalService(factory, reports, pdf);
        _tax = new SalesTaxReportService(factory, reports, pdf);
        _sites = new SiteService(factory, new SiteAccessService(factory));
        using (var ctx = Db())
        {
            var shelf = new StorageContainer { Name = "Shelf", ContainerType = ContainerType.Box };
            ctx.StorageContainers.Add(shelf);
            ctx.SaveChanges();
            _shelf = shelf.Id;
        }
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static AccountingJournalRequest Request(string format = "Generic", string granularity = "Daily", bool unexported = false,
        bool confirm = false, DateOnly? from = null, DateOnly? to = null) =>
        new(from ?? Today.AddDays(-1), to ?? Today.AddDays(1), granularity, format, null, unexported, confirm);

    /// <summary>The journal's total per account (debit +), after checking that every entry balances in every grouping.</summary>
    private Dictionary<string, decimal> Totals(int[]? sites = null)
    {
        foreach (var granularity in new[] { "Daily", "Monthly", "Shift" })
        {
            var p = _journal.Preview(Request(granularity: granularity), sites);
            Assert.True(p.Balanced);
            Assert.All(p.Entries, e => Assert.Equal(e.Debits, e.Credits));
            Assert.Equal(p.TotalDebits, p.TotalCredits);
        }
        return _journal.Preview(Request(), sites).Entries.SelectMany(e => e.Lines).GroupBy(l => l.Account)
            .Select(g => (g.Key, Amount: g.Sum(l => l.Debit - l.Credit))).Where(x => x.Amount != 0m).ToDictionary(x => x.Key, x => x.Amount);
    }

    private static void AssertPosted(Dictionary<string, decimal> actual, params (AccountingAccount Account, decimal Amount)[] expected) =>
        Assert.Equal(expected.Select(e => (Account: e.Account.ToString(), e.Amount)).OrderBy(e => e.Account),
            actual.Select(a => (Account: a.Key, Amount: a.Value)).OrderBy(e => e.Account));

    // ── Counter sales ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ASaleInSplitTenders_PostsEachToItsAccount()
    {
        var customer = SeedCustomer();
        _credit.Adjust(customer, 50m, "Prize", null, "boss");
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.SetCustomer(cart.Id, customer);
        Price(cart.Id, SeedLot("Box", ProductCategory.Box, cost: 60m), 100m);
        Price(cart.Id, SeedLot("Card", ProductCategory.Single, cost: 3m), 10m);
        _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Clerk);
        // 110 − 11 + 9.90 tax = 108.90.
        await Pay(cart.Id, ("Cash", 28.90m), ("Card", 30m), ("Check", 20m), ("StoreCredit", 30m));

        AssertPosted(Totals(),
            (CashDrawer, 48.90m), (CardClearing, 30m),
            (StoreCreditLiability, -20m), (CreditAdjustments, 50m),
            (SealedRetailSales, -100m), (SinglesSales, -10m), (SalesDiscounts, 11m), (SalesTaxPayable, -9.90m),
            (CostOfGoodsSold, 63m), (InventoryAsset, -63m));
        Assert.Equal(20m, _credit.Balance(customer));
    }

    [Fact]
    public async Task AGiftCard_IsALiabilityUntilItsSpent()
    {
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.AddGiftCard(cart.Id, "GC12345678", 25m, Clerk);
        await Pay(cart.Id, ("Cash", 25m));
        AssertPosted(Totals(), (CashDrawer, 25m), (GiftCardLiability, -25m));

        cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, SeedLot("Card", ProductCategory.Single, cost: 0m), 10m);
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 11m, Payments = [new CounterPaymentRequest { Tender = "GiftCard", Amount = 11m, Reference = "GC12345678" }],
        }, Clerk);
        AssertPosted(Totals(), (CashDrawer, 25m), (GiftCardLiability, -14m), (SinglesSales, -10m), (SalesTaxPayable, -1m));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReturn_ReversesTheSale_AndItsCostOnlyWhenRestocked(bool restock)
    {
        var customer = SeedCustomer();
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.SetCustomer(cart.Id, customer);
        Price(cart.Id, SeedLot("Bundle", ProductCategory.Bundle, cost: 30m), 50m);
        await Pay(cart.Id, ("Card", 55m));
        var line = Assert.Single(_returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).Lines);
        _returns.Return(cart.Id, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = restock, LocationId = restock ? _shelf : null }],
            Refunds = [new CounterPaymentRequest { Tender = "Card", Amount = 15m }, new CounterPaymentRequest { Tender = "StoreCredit", Amount = 40m }],
        }, SiteAccess.Unrestricted, Manager);

        var totals = Totals();
        Assert.Equal((40m, -40m, -50m, 50m), (totals["CardClearing"], totals["StoreCreditLiability"], totals["SealedRetailSales"], totals["SalesReturns"]));
        Assert.False(totals.ContainsKey("SalesTaxPayable"));
        Assert.False(totals.ContainsKey("CustomerDeposits"));
        Assert.Equal(restock ? 0m : 30m, totals.GetValueOrDefault("CostOfGoodsSold"));
        Assert.Equal(-_credit.Balance(customer), totals["StoreCreditLiability"]);
    }

    [Fact]
    public async Task AVoidedSale_LeavesNoMoneyAnywhere()
    {
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, SeedLot("Box", ProductCategory.Box, cost: 60m), 100m);
        await Pay(cart.Id, ("Cash", 110m));
        _returns.Void(cart.Id, "Wrong box", SiteAccess.Unrestricted, Manager);

        var totals = Totals();
        foreach (var account in new[] { CashDrawer, SalesTaxPayable, InventoryAsset, CostOfGoodsSold, CustomerDeposits })
            Assert.Equal(0m, totals.GetValueOrDefault(account.ToString()));
        Assert.Equal(0m, totals.GetValueOrDefault("SealedRetailSales") + totals.GetValueOrDefault("SalesReturns"));
    }

    [Fact]
    public async Task ATabsPayments_WaitInCustomerDeposits_UntilTheSale()
    {
        var customer = SeedCustomer();
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.SetCustomer(cart.Id, customer);
        Price(cart.Id, SeedLot("Box", ProductCategory.Box, cost: 0m), 100m);
        _checkout.AddPayment(cart.Id, new CounterPartialPaymentRequest { Tender = "Cash", Amount = 40m }, Clerk);

        AssertPosted(Totals(), (CashDrawer, 40m), (CustomerDeposits, -40m));
        var preview = _journal.Preview(Request(), null);
        Assert.Equal((1, 40m), (preview.PartialOrders, preview.PartialPayments));
        Assert.Empty(_tax.Report(Today.AddDays(-1), Today.AddDays(1), null).Rates);

        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 110m, PaidBefore = 40m, Payments = [new CounterPaymentRequest { Tender = "Cash", Amount = 70m }],
        }, Clerk);
        AssertPosted(Totals(), (CashDrawer, 110m), (SealedRetailSales, -100m), (SalesTaxPayable, -10m));
        Assert.Equal(0, _journal.Preview(Request(), null).PartialOrders);
    }

    [Fact]
    public async Task PricesThatIncludeTax_StillBalance()
    {
        new CounterSettingsService(new DataPath(_dir)).Update(s =>
            s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 8.375m, PricesIncludeTax = true });
        var settings = new CounterSettingsService(new DataPath(_dir));
        var checkout = new CheckoutService(new Factory(_opts), new SellableStockService(new Factory(_opts)), settings, _credit, _giftCards,
            new ListingService(new Factory(_opts), new Mock<ISalesSettingsService>().Object), new FakeEbayListingService(), NullLogger<CheckoutService>.Instance);
        var cart = checkout.Create(Site.DefaultSiteId, Clerk);
        foreach (var (category, price) in new[] { (ProductCategory.Single, 3.33m), (ProductCategory.Box, 7.77m), (ProductCategory.Bundle, 0.35m) })
        {
            var added = checkout.Add(cart.Id, SeedLot(category.ToString(), category, cost: 0.333m), 1, Clerk);
            checkout.UpdateLine(cart.Id, added.Lines.Last().Id, new CounterLineUpdateRequest { UnitPrice = price }, Clerk);
        }
        checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 7m }, Clerk);
        var total = checkout.Get(cart.Id).Total;
        await checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = total, Payments = [new CounterPaymentRequest { Tender = "Cash", Amount = total }] }, Clerk);

        var totals = Totals();
        Assert.Equal(total, totals["CashDrawer"]);
        Assert.InRange(Math.Abs(totals.GetValueOrDefault("CustomerDeposits")), 0m, 0m);
    }

    [Fact]
    public async Task ADepartmentCanPostToConsignorPayable_AndThenIsntRevenue()
    {
        int singles;
        using (var ctx = Db()) singles = ctx.Departments.Single(d => d.SystemKey == Departments.TcgSingles).Id;
        _chart.Update(new AccountingChartUpdateRequest(null, [new AccountingDepartmentUpdate(singles, "ConsignorPayable")]), "boss");
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, SeedLot("Consigned card", ProductCategory.Single, cost: 0m), 100m);
        _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Clerk);
        await Pay(cart.Id, ("Cash", 99m));
        AssertPosted(Totals(), (CashDrawer, 99m), (ConsignorPayable, -90m), (SalesTaxPayable, -9m));
    }

    // ── Marketplaces, stock and the register ─────────────────────────────────────────────────────────

    [Fact]
    public void AMarketplaceSale_PostsWithoutItsTax_AndIsApartInTheTaxReport()
    {
        SeedEbaySale(price: 40m, shipping: 5m, fees: 6m, label: 4m, tax: 3.60m, cost: 20m);
        AssertPosted(Totals(),
            (MarketplaceClearing, 35m), (SinglesSales, -40m), (ShippingCollected, -5m), (MarketplaceFees, 6m), (ShippingExpense, 4m),
            (CostOfGoodsSold, 20m), (InventoryAsset, -20m));

        var tax = _tax.Report(Today.AddDays(-1), Today.AddDays(1), null);
        Assert.Equal((0m, 0m), (tax.Store.Gross, tax.Store.NetTax));
        var ebay = Assert.Single(tax.Marketplaces);
        Assert.Equal(("Ebay", 1, 40m, 5m, (decimal?)3.60m), (ebay.Channel, ebay.Orders, ebay.Sales, ebay.Shipping, ebay.TaxRemitted));
    }

    [Fact]
    public void ARefundCardNexusGave_ComesOffTheSale_ThroughTheClearingAccount()
    {
        var product = SeedProduct("Card", ProductCategory.Single);
        var at = DateTime.UtcNow;
        using (var ctx = Db())
        {
            var order = new Order
            {
                CustomerId = SeedCustomer(), Channel = SalesChannel.CardNexus, Status = OrderStatus.Shipped, ShippedAt = at, OrderDate = at,
                ShippingChargedToBuyer = 5m, MarketplaceFees = 2m,
            };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, ProductId = product, NameSnapshot = "Card", Quantity = 1, UnitSalePrice = 40m, UnitCostSnapshot = 20m, StockRecordedAt = at });
            var sale = new CardNexusOrder { OrderNumber = "OR-1", OrderId = order.Id, Refunded = 15m };
            ctx.CardNexusOrders.Add(sale);
            ctx.SaveChanges();
            ctx.CardNexusRefundEntries.Add(new CardNexusRefundEntry { CardNexusOrderId = sale.Id, OrderId = order.Id, Goods = 10m, Shipping = 5m, CreatedAt = at });
            ctx.SaveChanges();
        }
        AssertPosted(Totals(),
            (MarketplaceClearing, 28m), (SinglesSales, -40m), (SalesReturns, 10m), (MarketplaceFees, 2m), (CostOfGoodsSold, 20m), (InventoryAsset, -20m));
    }

    [Fact]
    public void IntakesDeliveriesAndWriteOffs_MoveInventory()
    {
        var customer = SeedCustomer();
        var product = SeedProduct("Box", ProductCategory.Box);
        using (var ctx = Db())
        {
            var intake = new IntakeRecord { CustomerId = customer, SiteId = Site.DefaultSiteId, CashPaid = 20m, CreatedAt = DateTime.UtcNow };
            ctx.Intakes.Add(intake);
            var supplier = new Supplier { Name = "Distributor" };
            ctx.Suppliers.Add(supplier);
            ctx.SaveChanges();
            StoreCreditService.Post(ctx, customer, 15m, StoreCreditType.TradeInBuylist, "Trade-in", null, "clerk", intakeId: intake.Id);
            var po = new PurchaseOrder { SiteId = Site.DefaultSiteId, SupplierId = supplier.Id };
            ctx.PurchaseOrders.Add(po);
            ctx.SaveChanges();
            var line = new PurchaseOrderLine { PurchaseOrderId = po.Id, ProductId = product, QuantityOrdered = 3, UnitCost = 30m };
            ctx.Add(line);
            ctx.SaveChanges();
            ctx.PurchaseReceipts.Add(new PurchaseReceipt { PurchaseOrderId = po.Id, PurchaseOrderLineId = line.Id, Quantity = 3, LandedUnitCost = 33.3333m });
            var now = DateTime.UtcNow;
            ctx.InventoryWriteOffs.Add(new InventoryWriteOff { ProductId = product, ProductName = "Box", Quantity = 1, UnitCost = 12m, Reason = WriteOffReason.Stolen, SiteId = Site.DefaultSiteId, OccurredAt = now, CreatedAt = now });
            // Lost last month and found again today: only the return is in these dates.
            ctx.InventoryWriteOffs.Add(new InventoryWriteOff { ProductId = product, ProductName = "Box", Quantity = 1, UnitCost = 5m, Reason = WriteOffReason.Lost, SiteId = Site.DefaultSiteId, OccurredAt = now.AddDays(-40), CreatedAt = now, VoidedAt = now });
            ctx.SaveChanges();
        }
        AssertPosted(Totals(),
            (InventoryAsset, 20m + 15m + 100m - 12m + 5m), (SafeCash, -20m), (StoreCreditLiability, -15m), (InventoryNotBilled, -100m), (Shrinkage, 7m));
    }

    [Fact]
    public async Task ARegistersCashAndCount_PostInItsOwnShiftsEntry()
    {
        var shift = _shifts.Open(Site.DefaultSiteId, 100m, null, "clerk");
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, SeedLot("Box", ProductCategory.Box, cost: 0m), 100m);
        await Pay(cart.Id, ("Cash", 110m));
        _shifts.AddMovement(shift.Id, nameof(CashMovementType.Drop), 50m, "Safe", null, "clerk");
        Assert.Equal(shift.Id, Assert.Single(_journal.Preview(Request(), null).OpenShifts).Id);
        _shifts.Close(shift.Id, 158m, null, null, "clerk"); // 160 expected

        AssertPosted(Totals(), (CashDrawer, 58m), (SafeCash, 50m), (CashOverShort, 2m), (SealedRetailSales, -100m), (SalesTaxPayable, -10m));
        var preview = _journal.Preview(Request(granularity: "Shift"), null);
        Assert.Empty(preview.OpenShifts);
        Assert.Equal(shift.Id, Assert.Single(preview.Entries).ShiftId);
    }

    // ── Exporting ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ExportingDatesTwice_NeedsConfirming_AndUnexportedOnlySkipsThem()
    {
        await CashSale(10m);
        SeedEbaySale(40m, 0m, 0m, 0m, 0m, 0m, DateTime.UtcNow.AddDays(-5));
        var (csv, name) = _journal.Export(Request(), null, 7, "boss");
        Assert.StartsWith("Date,EntryType,", csv);
        Assert.StartsWith("journal-generic-", name);
        var batch = Assert.Single(_journal.Batches(null));
        Assert.Equal((11m, 11m, 3, false, "boss"), (batch.TotalDebits, batch.TotalCredits, batch.RowCount, batch.IsReExport, batch.ExportedByName));

        var refused = Assert.Throws<AccountingExportException>(() => _journal.Export(Request("QuickBooks"), null, 7, "boss"));
        Assert.True(refused.NeedsConfirm);
        // A whole range already exported leaves nothing; a wider one only its other days.
        Assert.False(Assert.Throws<AccountingExportException>(() => _journal.Export(Request(unexported: true), null, 7, "boss")).NeedsConfirm);
        var wider = _journal.Preview(Request(unexported: true, from: Today.AddDays(-10)), null);
        Assert.Equal((3, 40m), (wider.SkippedDays, wider.TotalDebits));

        _journal.Export(Request(confirm: true), null, 7, "boss");
        Assert.True(_journal.Batches(null)[0].IsReExport);
    }

    [Fact]
    public async Task AnAccountWithoutWhatTheFormatNeeds_BlocksTheExport()
    {
        await CashSale(10m);
        Assert.Contains("Cash Drawer / Undeposited Funds", _journal.Preview(Request("Xero"), null).Unmapped);
        Assert.Throws<AccountingExportException>(() => _journal.Export(Request("Xero"), null, null, "boss"));
        Assert.Empty(_journal.Batches(null));

        _chart.Update(new AccountingChartUpdateRequest(
            [new("CashDrawer", "Undeposited", "1000", null), new("SinglesSales", "Card sales", "4000", "x"), new("SalesTaxPayable", " ", "2200", null)], null), "boss");
        Assert.Equal("Sales Tax Payable", Assert.Single(_journal.Preview(Request("Xero"), null).Unmapped)); // no name
        _chart.Update(new AccountingChartUpdateRequest([new("SalesTaxPayable", "Sales Tax Payable", "2200", null)], null), "boss");
        var (csv, _) = _journal.Export(Request("Xero"), null, null, "boss");
        Assert.Contains(",1000,Tax Exempt,11.00", csv);
        Assert.Contains(",4000,Tax Exempt,-10.00", csv);
        Assert.Empty(_chart.Get().Accounts.Where(a => a.Name.Length == 0));
    }

    [Fact]
    public void TheChart_StoresOnlyWhatDiffersFromTheDefaults()
    {
        _chart.Update(new AccountingChartUpdateRequest([new("CashDrawer", "Till", null, null)], null), "boss");
        Assert.Equal("Till", _chart.Get().Accounts.Single(a => a.Account == "CashDrawer").Name);
        _chart.Update(new AccountingChartUpdateRequest([new("CashDrawer", "Cash Drawer / Undeposited Funds", "", "")], null), "boss");
        using var ctx = Db();
        Assert.Empty(ctx.AccountingAccountMappings);
        Assert.Throws<ReportRequestException>(() => _chart.Update(new AccountingChartUpdateRequest([new("Nope", "x", null, null)], null), "boss"));
        Assert.Throws<ReportRequestException>(() => _chart.Update(new AccountingChartUpdateRequest([new("CashDrawer", new string('x', 151), null, null)], null), "boss"));
        var department = ctx.Departments.First().Id;
        Assert.Throws<ReportRequestException>(() => _chart.Update(new AccountingChartUpdateRequest(null, [new(department, "CashDrawer")]), "boss"));
    }

    [Fact]
    public async Task ASitesExport_CountsOnlyForThatSite_AndFollowsItWhenItsDeleted()
    {
        await CashSale(10m);
        var shed = _sites.Create("Shed", null).Id;
        Assert.Empty(Totals([shed]));
        _journal.Export(Request(), [Site.DefaultSiteId], null, "boss");
        Assert.Empty(_journal.Preview(Request(), [shed]).Overlaps);
        Assert.Single(_journal.Preview(Request(), null).Overlaps);

        var annex = _sites.Create("Annex", null).Id;
        using (var ctx = Db())
        {
            ctx.AccountingExportBatches.Single().SiteIds = AccountingExportBatch.SiteKey([shed, annex]);
            ctx.SaveChanges();
        }
        _sites.Delete(shed, annex);
        using (var ctx = Db())
            Assert.Equal($"{annex}", ctx.AccountingExportBatches.Single().SiteIds);
    }

    // ── Sales tax ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheSalesTaxReport_SplitsTaxableAndExempt_AndNetsRefunds()
    {
        await CashSale(100m);
        // A tax-exempt sale.
        var exempt = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(exempt.Id, SeedLot("Resale", ProductCategory.Single, cost: 0m), 30m);
        _checkout.UpdateCart(exempt.Id, new CounterCartUpdateRequest { TaxExempt = true }, Clerk);
        await Pay(exempt.Id, ("Cash", 30m));
        // 20 (+ 2 tax) sold and returned.
        var back = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(back.Id, SeedLot("Returned", ProductCategory.Single, cost: 0m), 20m);
        await Pay(back.Id, ("Cash", 22m));
        var line = Assert.Single(_returns.Preview(back.Id, SiteAccess.Unrestricted, Manager).Lines);
        _returns.Return(back.Id, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = false }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 22m }],
        }, SiteAccess.Unrestricted, Manager);

        var (from, to) = (Today.AddDays(-1), Today.AddDays(1));
        var report = _tax.Report(from, to, null);
        var s = report.Store;
        Assert.Equal((150m, 120m, 30m, 20m, 100m), (s.Gross, s.Taxable, s.Exempt, s.TaxableRefunds, s.NetTaxable));
        Assert.Equal((12m, 2m, 10m), (s.TaxCollected, s.TaxRefunded, s.NetTax));
        Assert.Equal([(decimal?)10m, null], report.Rates.Select(r => r.Rate));
        Assert.Equal(("ExemptSale", 30m), (Assert.Single(report.Exempt).Reason, report.Exempt[0].Net));
        Assert.Equal(s.NetTax, report.Departments.Sum(d => d.Amounts.NetTax));
        // What the journal owes is what the report says.
        Assert.Equal(-s.NetTax, Totals()["SalesTaxPayable"]);

        var csv = _tax.Csv(from, to, null);
        Assert.Contains("Exempt,Tax-exempt customer or sale,,30.00", csv);
        Assert.Contains("Total,Store sales,,150.00,0.00,120.00,30.00,20.00,0.00,100.00,12.00,2.00,10.00,", csv);
        Assert.All(csv.Split('\n', StringSplitOptions.RemoveEmptyEntries), l => Assert.Equal(SalesTaxReportService.CsvColumns.Length, l.Split(',').Length));
        Assert.Equal("%PDF", Encoding.ASCII.GetString(_tax.Pdf(from, to, null), 0, 4));
        Assert.Equal("%PDF", Encoding.ASCII.GetString(_journal.Pdf(Request(), null), 0, 4));
        Assert.Empty(_journal.Batches(null)); // a PDF is no export
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private OmniCardDbContext Db() => new(_opts);

    private async Task CashSale(decimal price)
    {
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, SeedLot("Card", ProductCategory.Single, cost: 0m), price);
        await Pay(cart.Id, ("Cash", price * 1.1m));
    }

    private void Price(int cartId, int lot, decimal price)
    {
        var added = _checkout.Add(cartId, lot, 1, Clerk);
        _checkout.UpdateLine(cartId, added.Lines.Last().Id, new CounterLineUpdateRequest { UnitPrice = price }, Clerk);
    }

    private async Task Pay(int cartId, params (string Tender, decimal Amount)[] payments) =>
        await _checkout.Complete(cartId, new CounterCompleteRequest
        {
            ExpectedTotal = _checkout.Get(cartId).Total,
            Payments = payments.Select(p => new CounterPaymentRequest { Tender = p.Tender, Amount = p.Amount }).ToList(),
        }, Clerk);

    private int SeedCustomer()
    {
        using var ctx = Db();
        var c = new Customer { Name = "Alex" };
        ctx.Customers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int SeedProduct(string name, ProductCategory category)
    {
        using var ctx = Db();
        var product = new Product { Game = CardGame.Mtg, Category = category, Name = name };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int SeedLot(string name, ProductCategory category, decimal cost)
    {
        var product = SeedProduct(name, category);
        using var ctx = Db();
        var lot = new InventoryLot { ProductId = product, Quantity = 1, Condition = "NM", LocationId = _shelf, UnitCost = cost };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private void SeedEbaySale(decimal price, decimal shipping, decimal fees, decimal label, decimal tax, decimal cost, DateTime? when = null)
    {
        var product = SeedProduct("Card", ProductCategory.Single);
        var at = when ?? DateTime.UtcNow;
        using var ctx = Db();
        var order = new Order
        {
            CustomerId = SeedCustomer(), Channel = SalesChannel.Ebay, Status = OrderStatus.Shipped, ShippedAt = at, OrderDate = at,
            ShippingChargedToBuyer = shipping, MarketplaceFees = fees,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, ProductId = product, NameSnapshot = "Card", Quantity = 1, UnitSalePrice = price, UnitCostSnapshot = cost, StockRecordedAt = at });
        ctx.EbayOrders.Add(new EbayOrder { EbayOrderId = $"E-{order.Id}", OrderId = order.Id, CollectAndRemitTax = tax, ShippingLabelCost = label });
        ctx.SaveChanges();
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    { public OmniCardDbContext CreateDbContext() => new(o); }

    private sealed class DataPath(string dir) : IDataPathService
    {
        public string DataDirectory => dir;
        public string ScansDirectory => dir;
        public string TempScansDirectory => dir;
        public string SymbolsCacheDirectory => dir;
        public string LogsDirectory => dir;
        public string TradesDirectory => dir;
        public string? PendingDataDirectory => null;
        public bool IsMigrationPending => false;
        public void SetPendingDataDirectory(string path) { }
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}

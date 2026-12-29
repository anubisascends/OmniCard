using OmniCard.Shared.Inventory;

namespace OmniCard.Shared.Accounting;

/// <summary>What an accounting export posts to. Each one is mapped to an account of the store's own books
/// (<see cref="AccountingAccountMapping"/>). Stored by name: never rename one.</summary>
public enum AccountingAccount
{
    CashDrawer,
    CardClearing,
    OtherPayments,
    MarketplaceClearing,
    SafeCash,
    InventoryAsset,

    SalesTaxPayable,
    StoreCreditLiability,
    GiftCardLiability,
    CustomerDeposits,
    InventoryNotBilled,
    ConsignorPayable,

    SinglesSales,
    SealedRetailSales,
    EventRevenue,
    ShippingCollected,
    ConsignmentCommission,
    VendorCaseRental,

    SalesDiscounts,
    SalesReturns,

    CostOfGoodsSold,
    Shrinkage,
    MarketplaceFees,
    ShippingExpense,
    CashOverShort,
    CreditAdjustments,
    RoundingDifferences,
}

public enum AccountingAccountType { Asset, Liability, Revenue, ContraRevenue, Expense }

/// <summary>One bucket of the default chart of accounts: the name it has until the store types its own.</summary>
public sealed record AccountingAccountInfo(AccountingAccount Account, AccountingAccountType Type, string DefaultName, string Basis);

/// <summary>The default chart of accounts, and which departments post to which revenue account.</summary>
public static class AccountingAccounts
{
    public static IReadOnlyList<AccountingAccountInfo> All { get; } =
    [
        new(AccountingAccount.CashDrawer, AccountingAccountType.Asset, "Cash Drawer / Undeposited Funds", "Cash and checks taken, less cash refunds."),
        new(AccountingAccount.CardClearing, AccountingAccountType.Asset, "Card Processor Clearing", "Card payments, until the processor pays them out."),
        new(AccountingAccount.OtherPayments, AccountingAccountType.Asset, "Other Payments Clearing", "Payments taken as Other."),
        new(AccountingAccount.MarketplaceClearing, AccountingAccountType.Asset, "eBay / Marketplace Clearing", "eBay and TCGplayer sales less their fees, until paid out."),
        new(AccountingAccount.SafeCash, AccountingAccountType.Asset, "Safe & Petty Cash", "Cash dropped, paid out of or paid into the drawer, and cash paid for cards at Intake."),
        new(AccountingAccount.InventoryAsset, AccountingAccountType.Asset, "Inventory Asset", "Stock at cost: purchase orders received and intakes in, sales and write-offs out."),

        new(AccountingAccount.SalesTaxPayable, AccountingAccountType.Liability, "Sales Tax Payable", "Tax the store collected, less tax refunded. Never tax a marketplace remits."),
        new(AccountingAccount.StoreCreditLiability, AccountingAccountType.Liability, "Store Credit Liability", "Store credit customers can still spend."),
        new(AccountingAccount.GiftCardLiability, AccountingAccountType.Liability, "Gift Card Liability", "Gift card balances not yet spent."),
        new(AccountingAccount.CustomerDeposits, AccountingAccountType.Liability, "Customer Deposits & Open Orders", "Money paid before its sale completes (tabs, pre-orders), and sales not paid yet."),
        new(AccountingAccount.InventoryNotBilled, AccountingAccountType.Liability, "Inventory Received Not Billed", "Purchase orders received, until the supplier's bill is entered."),
        new(AccountingAccount.ConsignorPayable, AccountingAccountType.Liability, "Consignor Payable", "Sales of departments set to post here. OmniCard doesn't split consignment sales itself."),

        new(AccountingAccount.SinglesSales, AccountingAccountType.Revenue, "Singles & TCG Sales", "Sales before discounts and tax."),
        new(AccountingAccount.SealedRetailSales, AccountingAccountType.Revenue, "Sealed & Retail Sales", "Sales before discounts and tax."),
        new(AccountingAccount.EventRevenue, AccountingAccountType.Revenue, "Event Entry Revenue", "Entry fees before discounts and tax."),
        new(AccountingAccount.ShippingCollected, AccountingAccountType.Revenue, "Shipping Collected", "Shipping charged to buyers."),
        new(AccountingAccount.ConsignmentCommission, AccountingAccountType.Revenue, "Consignment Commission Revenue", "Sales of departments set to post here."),
        new(AccountingAccount.VendorCaseRental, AccountingAccountType.Revenue, "Vendor Case Rental Income", "Sales of departments set to post here."),

        new(AccountingAccount.SalesDiscounts, AccountingAccountType.ContraRevenue, "Sales Discounts", "Discounts, and sales paid with reward points."),
        new(AccountingAccount.SalesReturns, AccountingAccountType.ContraRevenue, "Sales Refunds & Returns", "Refunds before tax, in the period they were made."),

        new(AccountingAccount.CostOfGoodsSold, AccountingAccountType.Expense, "Cost of Goods Sold (COGS)", "What the copies sold had cost, less copies returned to stock."),
        new(AccountingAccount.Shrinkage, AccountingAccountType.Expense, "Inventory Shrinkage & Write-Offs", "Theft, loss, damage, gifts and giveaways at cost."),
        new(AccountingAccount.MarketplaceFees, AccountingAccountType.Expense, "Marketplace & Processing Fees", "Fees recorded on orders."),
        new(AccountingAccount.ShippingExpense, AccountingAccountType.Expense, "Shipping & Postage Expense", "Labels bought on eBay. Other postage isn't posted."),
        new(AccountingAccount.CashOverShort, AccountingAccountType.Expense, "Cash Drawer Over / Short", "Counted less expected cash when a register closes."),
        new(AccountingAccount.CreditAdjustments, AccountingAccountType.Expense, "Store Credit & Gift Card Adjustments", "Credit given or taken by hand, and event prizes."),
        new(AccountingAccount.RoundingDifferences, AccountingAccountType.Expense, "Rounding Differences", "Pennies left when a sale's parts are rounded to cents."),
    ];

    private static readonly Dictionary<AccountingAccount, AccountingAccountInfo> ByAccount = All.ToDictionary(a => a.Account);

    public static AccountingAccountInfo Info(AccountingAccount account) => ByAccount[account];

    /// <summary>Where a department's sales can post. Consignor payable is a liability: its sales aren't revenue.</summary>
    public static IReadOnlyList<AccountingAccount> DepartmentTargets { get; } =
    [
        AccountingAccount.SinglesSales, AccountingAccount.SealedRetailSales, AccountingAccount.EventRevenue,
        AccountingAccount.VendorCaseRental, AccountingAccount.ConsignmentCommission, AccountingAccount.ConsignorPayable,
    ];

    /// <summary>Where a department posts until the store says otherwise. No department (an imported marketplace order)
    /// counts as singles.</summary>
    public static AccountingAccount DefaultFor(Department? department) => department?.SystemKey switch
    {
        _ when department is null => AccountingAccount.SinglesSales,
        Departments.TcgSingles or Departments.Graded or Departments.Bulk => AccountingAccount.SinglesSales,
        Departments.Events => AccountingAccount.EventRevenue,
        _ => AccountingAccount.SealedRetailSales,
    };
}

/// <summary>The store's own account for an <see cref="AccountingAccount"/>. A row exists only where it differs from the
/// default. A blank <see cref="Name"/> means it isn't mapped.</summary>
public class AccountingAccountMapping
{
    public const int MaxNameLength = 150;
    public const int MaxCodeLength = 30;
    public const int MaxNoteLength = 500;

    public int Id { get; set; }
    public AccountingAccount Account { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The account's number in the books. Xero needs one; QuickBooks goes by name.</summary>
    public string? Code { get; set; }
    public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string UpdatedByName { get; set; } = "";
}

/// <summary>The account a department's sales post to, where the store changed it from
/// <see cref="AccountingAccounts.DefaultFor"/>.</summary>
public class AccountingDepartmentRule
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    public AccountingAccount Account { get; set; }
}

public enum AccountingExportFormat { QuickBooks, Xero, Generic }

public enum AccountingGranularity { Daily, Monthly, Shift }

/// <summary>A journal export that was downloaded: its days count as exported, so exporting them again asks first.</summary>
public class AccountingExportBatch
{
    public int Id { get; set; }
    /// <summary>First and last day (server-local, both included).</summary>
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    /// <summary>The sites it covered as <c>1,3</c>, ascending; null = every site.</summary>
    public string? SiteIds { get; set; }
    public AccountingExportFormat Format { get; set; }
    public AccountingGranularity Granularity { get; set; }
    public decimal TotalDebits { get; set; }
    public decimal TotalCredits { get; set; }
    public int RowCount { get; set; }
    /// <summary>Some of its days had been exported before, and the user went ahead.</summary>
    public bool IsReExport { get; set; }
    public int? ExportedByUserId { get; set; }
    public string ExportedByName { get; set; } = "";
    public DateTime ExportedAt { get; set; }

    public const int MaxSiteIdsLength = 1000;

    public static string? SiteKey(IReadOnlyCollection<int>? siteIds) =>
        siteIds is null ? null : string.Join(',', siteIds.Distinct().Order());

    public IReadOnlyList<int>? Sites() =>
        SiteIds?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();

    /// <summary>Whether it covered any of <paramref name="siteIds"/> (null = every site).</summary>
    public bool CoversAny(IReadOnlyCollection<int>? siteIds) =>
        siteIds is null || Sites() is not { } mine || mine.Any(siteIds.Contains);
}

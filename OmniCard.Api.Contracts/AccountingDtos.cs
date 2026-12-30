namespace OmniCard.Api.Contracts;

// ── Accounting (Administration ▸ Accounting, Reports ▸ Accounting export, Reports ▸ Sales tax) ───────────────

/// <summary>One bucket of the chart of accounts and the store's own account for it. A blank <see cref="Name"/> = not
/// mapped. <see cref="Account"/> is the bucket's key, <see cref="Type"/> Asset, Liability, Revenue, ContraRevenue or
/// Expense.</summary>
public sealed record AccountingAccountDto(
    string Account, string Type, string DefaultName, string Basis, string Name, string? Code, string? Note);

/// <summary>The account a department's sales post to.</summary>
public sealed record AccountingDepartmentDto(int DepartmentId, string Name, bool IsActive, string Account, string DefaultAccount);

public sealed record AccountingChartDto(
    IReadOnlyList<AccountingAccountDto> Accounts, IReadOnlyList<AccountingDepartmentDto> Departments,
    IReadOnlyList<string> DepartmentTargets);

public sealed record AccountingAccountUpdate(string Account, string? Name, string? Code, string? Note);

public sealed record AccountingDepartmentUpdate(int DepartmentId, string Account);

/// <summary>Accounts and departments to change; the ones left out stay as they are.</summary>
public sealed record AccountingChartUpdateRequest(
    IReadOnlyList<AccountingAccountUpdate>? Accounts, IReadOnlyList<AccountingDepartmentUpdate>? Departments);

/// <summary>A journal to preview or export. Days are the server's (both included). <see cref="Granularity"/>:
/// Daily, Monthly or Shift. <see cref="Format"/>: QuickBooks, Xero or Generic. <see cref="UnexportedOnly"/> leaves out
/// days exported before; without it, exporting such days again needs <see cref="ConfirmReExport"/>.</summary>
public sealed record AccountingJournalRequest(
    DateOnly From, DateOnly To, string? Granularity, string? Format, int? SiteId, bool UnexportedOnly = false,
    bool ConfirmReExport = false);

public sealed record AccountingJournalLineDto(
    string Account, string AccountName, string? AccountCode, string? Department, decimal Debit, decimal Credit);

public sealed record AccountingJournalEntryDto(
    string Number, DateOnly Date, DateOnly From, int? ShiftId, decimal Debits, decimal Credits,
    IReadOnlyList<AccountingJournalLineDto> Lines);

/// <summary>A register still open that took money in the dates.</summary>
public sealed record AccountingOpenShiftDto(int Id, string SiteName, DateTime OpenedAt, string OpenedByName);

/// <summary><see cref="Unmapped"/>: accounts the journal posts to (by default name) that lack what the format needs (a name, or a code
/// for Xero); the export is refused until they have it. <see cref="PartialOrders"/>/<see cref="PartialPayments"/>:
/// orders not finished yet with money on them. <see cref="IncludesToday"/>: the last day isn't over.</summary>
public sealed record AccountingJournalPreviewDto(
    IReadOnlyList<AccountingJournalEntryDto> Entries, decimal TotalDebits, decimal TotalCredits, bool Balanced, int RowCount,
    IReadOnlyList<string> Unmapped, IReadOnlyList<AccountingExportBatchDto> Overlaps, int SkippedDays,
    IReadOnlyList<AccountingOpenShiftDto> OpenShifts, int PartialOrders, decimal PartialPayments, bool IncludesToday);

/// <summary><see cref="Sites"/> null = every site.</summary>
public sealed record AccountingExportBatchDto(
    int Id, DateOnly StartDate, DateOnly EndDate, string Format, string Granularity, IReadOnlyList<string>? Sites,
    decimal TotalDebits, decimal TotalCredits, int RowCount, bool IsReExport, string ExportedByName, DateTime ExportedAt);

/// <summary>One part of the sales tax report. Money is before tax. Gross − discounts = taxable + exempt; refunds are
/// apart. <see cref="NetTaxable"/> = taxable − taxable refunds; <see cref="NetTax"/> = tax collected − tax refunded.</summary>
public sealed record SalesTaxAmountsDto(
    decimal Gross, decimal Discounts, decimal Taxable, decimal Exempt, decimal TaxableRefunds, decimal ExemptRefunds,
    decimal NetTaxable, decimal TaxCollected, decimal TaxRefunded, decimal NetTax);

/// <summary>A site's sales at one tax rate (percent); a null <see cref="Rate"/> = its untaxed sales.</summary>
public sealed record SalesTaxRateRowDto(int SiteId, string SiteName, decimal? Rate, SalesTaxAmountsDto Amounts);

/// <summary>A null <see cref="Name"/> = no department (shipping, imported orders).</summary>
public sealed record SalesTaxDepartmentRowDto(int? DepartmentId, string? Name, SalesTaxAmountsDto Amounts);

/// <summary>Untaxed sales by why: ExemptSale, NonTaxableItem, ZeroRate, NotCalculated or Shipping.</summary>
public sealed record SalesTaxExemptRowDto(string Reason, decimal Sales, decimal Refunds, decimal Net);

/// <summary>A marketplace's sales, whose tax it collects and remits itself. <see cref="TaxRemitted"/> is null where
/// OmniCard isn't told (TCGplayer).</summary>
public sealed record SalesTaxMarketplaceRowDto(
    string Channel, int Orders, decimal Sales, decimal Shipping, decimal Refunds, decimal? TaxRemitted);

/// <summary><see cref="Store"/> and the breakdowns are the store's own sales only: marketplace sales are apart, so their
/// tax is never paid twice. <see cref="GiftCardsLoaded"/> are not sales.</summary>
public sealed record SalesTaxReportDto(
    SalesTaxAmountsDto Store, IReadOnlyList<SalesTaxRateRowDto> Rates, IReadOnlyList<SalesTaxDepartmentRowDto> Departments,
    IReadOnlyList<SalesTaxExemptRowDto> Exempt, IReadOnlyList<SalesTaxMarketplaceRowDto> Marketplaces, decimal GiftCardsLoaded);

using OmniCard.Shared.CardNexus;

namespace OmniCard.CardNexus;

/// <summary><c>GET /account/balance</c>, and the data of a <c>balance.updated</c> webhook.</summary>
public sealed record CardNexusAccountBalance(CardNexusMoney Available, CardNexusMoney Pending, DateTime UpdatedAt);

/// <summary><c>GET /sales/stats</c>.</summary>
public sealed record CardNexusSalesStats(string Currency, CardNexusSalesCount AwaitingShipment, CardNexusSalesCount Shipped, CardNexusMoney PendingFunds);

public sealed record CardNexusSalesCount(int Count, CardNexusMoney Value);

/// <summary><c>GET /sales/report</c>. <see cref="CardNexusReportTotals.Net"/> isn't exactly the payout: an insurance premium
/// may come off that too.</summary>
public sealed record CardNexusSalesReport(string Currency, CardNexusReportPeriod Period, CardNexusReportTotals Totals, CardNexusReportExcluded? Excluded = null);

public sealed record CardNexusReportPeriod(string From, string To, string? TimeZone = null);

public sealed record CardNexusReportTotals(int Orders, int Cards, CardNexusMoney Revenue, CardNexusMoney Refunded, CardNexusMoney SellerFees,
    CardNexusMoney Net, CardNexusMoney ItemSales, CardNexusMoney Shipping, int CancelledOrders = 0);

/// <param name="OtherCurrencyOrders">Orders left out: they were in another currency.</param>
public sealed record CardNexusReportExcluded(int OtherCurrencyOrders = 0);

/// <summary>One of <c>GET /financial/monthly-reports</c>.</summary>
public sealed record CardNexusStatement(string Id, CardNexusStatementPeriod Period, string Status, CardNexusMoney? SellerFees = null,
    int OrderCount = 0, int PurchaseCount = 0, bool HasInvoice = false, bool HasCsv = false, DateTime CreatedAt = default);

public sealed record CardNexusStatementPeriod(int Year, int Month);

// ── Offers ──

/// <summary>An offer: in a list without its <see cref="Items"/> and <see cref="Proposals"/>.</summary>
public sealed record CardNexusOfferInfo(string Id, string Status, CardNexusOfferParty Buyer, CardNexusMoney OriginalTotal, DateTime CreatedAt, DateTime UpdatedAt,
    int ItemCount = 0, int TotalQuantity = 0, CardNexusProposal? CurrentProposal = null, string? AwaitingResponseFrom = null,
    int BuyerProposalCount = 0, string? VoidReason = null, DateTime? ExpiresAt = null, IReadOnlyList<CardNexusOfferAction>? Actions = null,
    IReadOnlyList<CardNexusOfferItem>? Items = null, IReadOnlyList<CardNexusProposal>? Proposals = null);

public sealed record CardNexusOfferParty(string? Id = null, string? Username = null);

/// <param name="Id">"accept", "decline", "counter", "cancel" or "add-to-cart" (the buyer's).</param>
public sealed record CardNexusOfferAction(string Id);

/// <param name="AuthorRole">"buyer" or "seller".</param>
public sealed record CardNexusProposal(string Id, string AuthorRole, CardNexusMoney Total, DateTime CreatedAt = default,
    IReadOnlyList<CardNexusProposalItem>? Items = null);

public sealed record CardNexusProposalItem(string ListingId, CardNexusMoney? OfferedUnitPrice = null);

public sealed record CardNexusOfferItem(string ListingId, string ProductName, int Quantity, CardNexusMoney OriginalUnitPrice, string? ImageUrl = null);

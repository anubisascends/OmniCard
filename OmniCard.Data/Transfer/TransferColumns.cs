using System.Reflection;
using OmniCard.Shared.Accounting;
using OmniCard.Shared.Dashboard;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Reports;
using OmniCard.Shared.Rewards;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Security;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Trades;
using OmniCard.Shared.Views;

namespace OmniCard.Data.Transfer;

/// <summary>A column a transfer rewrites: the entity and its property.</summary>
public sealed record TransferColumn(Type Entity, string Property)
{
    public PropertyInfo Info { get; } = Entity.GetProperty(Property)
        ?? throw new InvalidOperationException($"{Entity.Name} has no property {Property}.");
}

/// <summary>The columns an import rewrites on the way in.</summary>
public static class TransferColumns
{
    /// <summary>
    /// Every column holding a user id. OmniCard Personal has one user, its owner; on the server whatever the
    /// owner had (preferences, views, searches, dashboards, claims) becomes the importing admin's. A new
    /// entity with a user id must be listed here (<c>TransferImporterTests</c> checks the model).
    /// </summary>
    public static readonly IReadOnlyList<TransferColumn> UserIds =
    [
        new(typeof(UserPreference), nameof(UserPreference.UserId)),
        new(typeof(SavedView), nameof(SavedView.UserId)),
        new(typeof(SavedViewDefault), nameof(SavedViewDefault.UserId)),
        new(typeof(SavedSearch), nameof(SavedSearch.UserId)),
        new(typeof(DashboardLayout), nameof(DashboardLayout.UserId)),
        new(typeof(ScanBatch), nameof(ScanBatch.ClaimedByUserId)),
        new(typeof(KioskSession), nameof(KioskSession.ClaimedByUserId)),
        new(typeof(IntakeRecord), nameof(IntakeRecord.CreatedByUserId)),
        new(typeof(StoreCreditEntry), nameof(StoreCreditEntry.CreatedByUserId)),
        new(typeof(RewardPointTransaction), nameof(RewardPointTransaction.CreatedByUserId)),
        new(typeof(Order), nameof(Order.CashierUserId)),
        new(typeof(OrderLine), nameof(OrderLine.PriceOverriddenByUserId)),
        new(typeof(OrderPayment), nameof(OrderPayment.CreatedByUserId)),
        new(typeof(GiftCard), nameof(GiftCard.CreatedByUserId)),
        new(typeof(GiftCardEntry), nameof(GiftCardEntry.CreatedByUserId)),
        new(typeof(OrderReturn), nameof(OrderReturn.CreatedByUserId)),
        new(typeof(RepriceRun), nameof(RepriceRun.UserId)),
        new(typeof(RegisterShift), nameof(RegisterShift.OpenedByUserId)),
        new(typeof(RegisterShift), nameof(RegisterShift.ClosedByUserId)),
        new(typeof(CashMovement), nameof(CashMovement.CreatedByUserId)),
        new(typeof(PurchaseOrder), nameof(PurchaseOrder.CreatedByUserId)),
        new(typeof(PurchaseReceipt), nameof(PurchaseReceipt.ReceivedByUserId)),
        new(typeof(AuditEvent), nameof(AuditEvent.UserId)),
        new(typeof(AuditEvent), nameof(AuditEvent.ApprovedByUserId)),
        new(typeof(ProductOpening), nameof(ProductOpening.OpenedByUserId)),
        new(typeof(InventoryWriteOff), nameof(InventoryWriteOff.CreatedByUserId)),
        new(typeof(InventoryWriteOff), nameof(InventoryWriteOff.VoidedByUserId)),
        new(typeof(PickReport), nameof(PickReport.CreatedByUserId)),
        new(typeof(StockTransfer), nameof(StockTransfer.CreatedByUserId)),
        new(typeof(StockTransfer), nameof(StockTransfer.DispatchedByUserId)),
        new(typeof(StockTransfer), nameof(StockTransfer.ReceivedByUserId)),
        new(typeof(StockTransfer), nameof(StockTransfer.CancelledByUserId)),
        new(typeof(PickReportLine), nameof(PickReportLine.VerifiedByUserId)),
        new(typeof(CustomSqlReport), nameof(CustomSqlReport.CreatedByUserId)),
        new(typeof(AccountingExportBatch), nameof(AccountingExportBatch.ExportedByUserId)),
        new(typeof(LocationMovement), nameof(LocationMovement.MovedByUserId)),
        new(typeof(LocationMovement), nameof(LocationMovement.LastEditedByUserId)),
        new(typeof(LocationMovementEdit), nameof(LocationMovementEdit.EditedByUserId)),
    ];

    /// <summary>Columns that may hold a full path into the data folder (older rows; trade photos). A path
    /// under the source data folder is moved to the same place under the server's.</summary>
    public static readonly IReadOnlyList<TransferColumn> Paths =
    [
        new(typeof(InventoryLot), nameof(InventoryLot.ScanImagePath)),
        new(typeof(InventoryLot), nameof(InventoryLot.TradePhotoPath)),
        new(typeof(StockTransferItem), nameof(StockTransferItem.ScanImagePath)),
        new(typeof(Trade), nameof(Trade.PhotoPath)),
        new(typeof(Trade), nameof(Trade.OffDbPhotoPath)),
        new(typeof(TradeSession), nameof(TradeSession.ReceivedPhotoPath)),
    ];

    /// <summary><paramref name="path"/> moved from <paramref name="sourceDataDirectory"/> to
    /// <paramref name="targetDataDirectory"/> when it is a full path under the source; otherwise unchanged.
    /// Works across Windows and Linux paths (the server may run on either).</summary>
    public static string? MovePath(string? path, string sourceDataDirectory, string targetDataDirectory)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(sourceDataDirectory))
            return path;
        var normalized = path.Replace('\\', '/');
        var source = sourceDataDirectory.Replace('\\', '/').TrimEnd('/') + "/";
        if (!normalized.StartsWith(source, StringComparison.OrdinalIgnoreCase))
            return path;
        var rest = normalized[source.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
        return Path.Combine([targetDataDirectory, .. rest]);
    }
}

using OmniCard.Shared.Inventory;

namespace OmniCard.Shared.Audit;

/// <summary>The two papers of a stock transfer between sites.</summary>
public interface IStockTransferPdfExporter
{
    /// <summary>The packing slip that travels with the parcel: what's in it, tick-boxes and signature lines.</summary>
    void ExportPackingSlip(StockTransfer transfer, string fromSite, string toSite, string filePath);

    /// <summary>The receiving discrepancy summary: what was sent, what arrived, and why they differ.</summary>
    void ExportDiscrepancies(StockTransfer transfer, string fromSite, string toSite, string filePath);
}

namespace OmniCard.Shared.Sales;

public interface IReceiptService
{
    /// <summary>Builds the receipt content model for an order. Throws if the order is not found.</summary>
    ReceiptDocument BuildReceipt(int orderId);

    /// <summary>An empty slip carrying the receipt's company header and paper settings.</summary>
    SlipDocument NewSlip(string title);
}

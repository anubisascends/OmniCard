namespace OmniCard.Shared.Inventory;

/// <summary>
/// Another barcode a <see cref="Product"/> is sold under, besides its main <see cref="Product.Upc"/>: a
/// manufacturer's new packaging, a multi-pack's case code. Scanning it finds the product like the main one does.
/// One barcode belongs to one product (<see cref="Key"/> is unique).
/// </summary>
public class ProductBarcode
{
    public const int MaxCodeLength = 64;

    public int Id { get; set; }
    public int ProductId { get; set; }
    /// <summary>The barcode as saved (digits only for a numeric barcode).</summary>
    public string Code { get; set; } = "";
    /// <summary><see cref="Barcodes.Key"/> of <see cref="Code"/>: what a scan is compared with.</summary>
    public string Key { get; set; } = "";
}

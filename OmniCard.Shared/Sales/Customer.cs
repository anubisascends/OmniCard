namespace OmniCard.Shared.Sales;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? TcgPlayerUsername { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string? Country { get; set; }
    public string? Notes { get; set; }
    /// <summary>Buys without sales tax (a reseller, a charity): counter sales to this customer charge none.</summary>
    public bool TaxExempt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales.CardNexus;

/// <summary>Finds or makes the OmniCard customer of a CardNexus buyer. The user name is the key, so a repeat buyer is one
/// customer whatever name or address they ship to.</summary>
public static class CardNexusCustomerMatcher
{
    /// <summary>The buyer's customer, tracked in <paramref name="ctx"/> (a new one is added, not saved), with the sale's
    /// ship-to details unless they already came from a newer sale.</summary>
    public static Customer FindOrCreate(OmniCardDbContext ctx, CardNexusSale sale)
    {
        var username = sale.Buyer.Username.Trim();
        var key = username.ToLowerInvariant();
        var customer = ctx.Customers.FirstOrDefault(c => c.CardNexusBuyerUsername != null && c.CardNexusBuyerUsername.ToLower() == key);
        if (customer is null)
            ctx.Customers.Add(customer = new Customer { Name = username, CardNexusBuyerUsername = username, CreatedAt = DateTime.UtcNow });
        ApplyContact(ctx, customer, sale);
        return customer;
    }

    private static void ApplyContact(OmniCardDbContext ctx, Customer customer, CardNexusSale sale)
    {
        // Each sale only once: what staff corrected since stays when the same sale is read again.
        if (customer.CardNexusContactAsOf is DateTime asOf && sale.PlacedAt <= asOf) return;
        customer.CardNexusContactAsOf = sale.PlacedAt;

        if (sale.ShippingAddress is { } a)
        {
            // A name staff typed stays: only a customer still called by their user name takes the real one.
            if (Text(a.RecipientName) is { } name && string.Equals(customer.Name, customer.CardNexusBuyerUsername, StringComparison.OrdinalIgnoreCase))
                customer.Name = name.Length > 200 ? name[..200] : name;
            customer.Phone = Text(a.Phone) ?? customer.Phone;
            // Taken whole, so two orders' parts never mix.
            if (Text(a.Line1) is { } line1)
            {
                customer.AddressLine1 = line1;
                customer.AddressLine2 = Text(a.Line2);
                customer.City = Text(a.City);
                customer.State = Text(a.State);
                customer.PostalCode = Text(a.PostalCode);
                customer.Country = Text(a.CountryCode);
            }
        }

        // Made for one sale and only forwarded, so it never replaces an address of the customer's own, only an earlier
        // sale's.
        if (Text(sale.BuyerContactEmail) is { } email
            && (Text(customer.Email) is not { } current
                || ctx.CardNexusOrders.Any(o => o.BuyerUsername == customer.CardNexusBuyerUsername && o.BuyerContactEmail == current)))
            customer.Email = email;
    }

    private static string? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

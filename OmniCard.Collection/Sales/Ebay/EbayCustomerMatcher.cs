using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales.Ebay;

/// <summary>What eBay sends instead of a buyer's details once an order is more than 90 days old.</summary>
public static class EbayPii
{
    /// <summary>Whether <paramref name="value"/> is no usable detail: blank, or masked (runs of <c>*</c>, eBay's
    /// "Redacted…" placeholders).</summary>
    public static bool IsMasked(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var v = value.Trim();
        if (v.Contains("**", StringComparison.Ordinal)) return true;
        if (v.All(c => c == '*' || c == 'x' || c == 'X' || char.IsWhiteSpace(c) || c == '-')) return true;
        return v.StartsWith("Redacted", StringComparison.OrdinalIgnoreCase)
            || v.StartsWith("Masked", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The value when it is usable, else null.</summary>
    public static string? Usable(string? value) => IsMasked(value) ? null : value!.Trim();
}

/// <summary>
/// Finds or makes the OmniCard customer of an eBay buyer. The eBay user name is the key (so a repeat buyer is one
/// customer, whatever name or address they ship to). Contact details come only from an order at least as new as the one
/// they last came from (<see cref="Customer.EbayContactAsOf"/>), field by field, and never a blank or masked value: an old
/// order re-synced after eBay masked it never wipes what was kept.
/// </summary>
public static class EbayCustomerMatcher
{
    public const int MaxNameLength = 200;

    /// <summary>The customer for <paramref name="order"/>'s buyer (tracked in <paramref name="ctx"/>; a new one is added,
    /// not saved). <paramref name="known"/> caches customers already looked up in this run.</summary>
    public static Customer FindOrCreate(OmniCardDbContext ctx, EbayOrderSnapshot order, Dictionary<string, Customer>? known = null)
    {
        var username = order.Buyer.Username?.Trim();
        var key = string.IsNullOrEmpty(username) ? null : username.ToLowerInvariant();
        Customer? customer = null;
        if (key is not null && known?.TryGetValue(key, out var cached) == true)
            customer = cached;
        if (customer is null && key is not null)
        {
            customer = ctx.Customers.Local.FirstOrDefault(c => string.Equals(c.EbayUsername, username, StringComparison.OrdinalIgnoreCase))
                ?? ctx.Customers.FirstOrDefault(c => c.EbayUsername != null && c.EbayUsername.ToLower() == key);
        }

        if (customer is null)
        {
            var name = EbayPii.Usable(order.Buyer.FullName) ?? username ?? $"eBay buyer {order.OrderId}";
            customer = new Customer
            {
                Name = Truncate(name, MaxNameLength),
                EbayUsername = username,
                CreatedAt = DateTime.UtcNow,
            };
            ctx.Customers.Add(customer);
        }
        if (key is not null && known is not null)
            known[key] = customer;

        ApplyContact(customer, order);
        return customer;
    }

    /// <summary>Takes the order's contact details onto <paramref name="customer"/> when the order is at least as new as
    /// where they came from; each field only when the order's value is usable. Returns whether anything changed.</summary>
    public static bool ApplyContact(Customer customer, EbayOrderSnapshot order)
    {
        if (customer.EbayContactAsOf is DateTime asOf && order.CreationDate < asOf)
            return false;

        var b = order.Buyer;
        var changed = false;
        void Set(string? value, Func<string?> get, Action<string?> set)
        {
            var usable = EbayPii.Usable(value);
            if (usable is null || string.Equals(get(), usable, StringComparison.Ordinal)) return;
            set(usable);
            changed = true;
        }

        // The name stays as staff typed it; only a customer still named by their user name takes the real one.
        if (EbayPii.Usable(b.FullName) is { } fullName
            && (string.IsNullOrWhiteSpace(customer.Name)
                || string.Equals(customer.Name, customer.EbayUsername, StringComparison.OrdinalIgnoreCase)
                || customer.Name.StartsWith("eBay buyer ", StringComparison.Ordinal)))
        {
            customer.Name = Truncate(fullName, MaxNameLength);
            changed = true;
        }
        Set(b.Email, () => customer.Email, v => customer.Email = v);
        Set(b.Phone, () => customer.Phone, v => customer.Phone = v);
        // An address is taken whole when its first line is usable, so two orders' parts never mix.
        if (EbayPii.Usable(b.AddressLine1) is not null)
        {
            Set(b.AddressLine1, () => customer.AddressLine1, v => customer.AddressLine1 = v);
            var line2 = EbayPii.Usable(b.AddressLine2);
            if (!string.Equals(customer.AddressLine2, line2, StringComparison.Ordinal))
            {
                customer.AddressLine2 = line2;
                changed = true;
            }
            Set(b.City, () => customer.City, v => customer.City = v);
            Set(b.State, () => customer.State, v => customer.State = v);
            Set(b.PostalCode, () => customer.PostalCode, v => customer.PostalCode = v);
            Set(b.Country, () => customer.Country, v => customer.Country = v);
        }

        if (changed || customer.EbayContactAsOf is null || order.CreationDate > customer.EbayContactAsOf)
        {
            // Only an order that had something usable moves the "as of" date forward.
            if (changed || HasAnyUsable(b))
                customer.EbayContactAsOf = order.CreationDate;
        }
        return changed;
    }

    private static bool HasAnyUsable(EbayBuyerSnapshot b) =>
        new[] { b.FullName, b.Email, b.Phone, b.AddressLine1 }.Any(v => EbayPii.Usable(v) is not null);

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}

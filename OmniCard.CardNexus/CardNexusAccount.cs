namespace OmniCard.CardNexus;

/// <summary><c>GET /account/me</c>. <paramref name="Seller"/> is null until the account has a seller profile.</summary>
public sealed record CardNexusAccount(string Id, string Username, CardNexusSeller? Seller, IReadOnlyList<string> Scopes);

public sealed record CardNexusSeller(string Currency, bool ShippingManagedByCardNexus);

public static class CardNexusScopes
{
    public const string AccountRead = "account:read";
    /// <summary>Everything.</summary>
    public const string All = "*";

    /// <summary>What the whole integration needs (orders, stock, labels, statements, offers), so a store makes its key once.</summary>
    public static readonly IReadOnlyList<string> Needed =
    [
        AccountRead, "inventory:read", "inventory:write", "listings:read", "listings:write",
        "sales:read", "sales:write", "financial:read", "offers:read", "offers:write",
    ];

    public static IReadOnlyList<string> Missing(IReadOnlyCollection<string> granted) =>
        granted.Contains(All) ? [] : Needed.Where(s => !granted.Contains(s)).ToList();
}

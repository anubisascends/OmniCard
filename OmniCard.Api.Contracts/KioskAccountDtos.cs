namespace OmniCard.Api.Contracts;

// --- A customer's own account at a kiosk (/api/kiosk/account) ---
// Shown on a shared screen in the shop. Never staff notes, order history, or anything naming another customer.
// The customer is always the signed-in one: no request here carries a customer id.

/// <summary>Sign in at a kiosk. <see cref="Login"/> is the email address or phone number on file.</summary>
public sealed record KioskCustomerSignInRequest(string? Login, string? Pin);

/// <summary>A new customer makes their own account: a name, an email address or phone number (or both), and a PIN.</summary>
public sealed record KioskCustomerSignUpRequest(string? Name, string? Email, string? Phone, string? Pin);

/// <summary>Send a code to a customer's email address, to set their PIN with. The answer never says whether it is on file.</summary>
public sealed record KioskPinCodeRequest(string? Email);

/// <summary>Set the PIN with the code from the email.</summary>
public sealed record KioskPinByCodeRequest(string? Code, string? NewPin);

/// <summary>The signed-in customer. <see cref="Rewards"/> is null while the store runs no reward program.</summary>
public sealed record KioskCustomerAccountDto
{
    public string Name { get; init; } = "";
    /// <summary>How the store reaches them, shown when they sign up for an event. Mostly hidden (<c>a•••@example.com</c>):
    /// enough to recognise, on a screen other customers use.</summary>
    public string? ContactEmail { get; init; }
    public string? ContactPhone { get; init; }
    public KioskRewardsDto? Rewards { get; init; }
    /// <summary>Store credit to spend, and the last changes to it (newest first). Read only: nothing here changes it.</summary>
    public decimal StoreCreditBalance { get; init; }
    public IReadOnlyList<KioskStoreCreditEntryDto> StoreCreditHistory { get; init; } = [];
    public KioskAddressDto Address { get; init; } = new();
    public bool CanEditAddress { get; init; }
    /// <summary>Open requests on the buy list, and how many are allowed.</summary>
    public int BuyListActive { get; init; }
    public int BuyListMax { get; init; }
    /// <summary>Copies waiting at the counter for the customer.</summary>
    public int OnHold { get; init; }
    /// <summary>Seconds without a touch before the kiosk signs the customer out.</summary>
    public int TimeoutSeconds { get; init; }
}

public sealed record KioskRewardsDto(RewardLevelRefDto? Level, int Points, RewardProgressDto? Next);

/// <summary>One change of the customer's store credit. No reason and no staff name: staff write those for themselves.
/// <see cref="Type"/> as on <c>StoreCreditEntryDto</c>; <see cref="Order"/> = the order's number, if it was one.</summary>
public sealed record KioskStoreCreditEntryDto(string Type, decimal Amount, decimal BalanceAfter, DateTime At, string? Order);

/// <summary>An address, read or sent back changed (all empty = none on file).</summary>
public sealed record KioskAddressDto
{
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; }
}

public sealed record KioskChangePinRequest(string? CurrentPin, string? NewPin);

/// <summary>A card of the catalog, in stock or not, to put on the buy list.</summary>
public sealed record KioskCatalogCardDto(string Game, string CardId, string Name, string SetCode, string SetName, string Number,
    string Rarity, string? ImageUri);

/// <summary>A card on the signed-in customer's buy list. <see cref="Status"/>: <c>Active</c> (looking) | <c>Matched</c>
/// (a copy came in, staff are checking it) | <c>OnHold</c> (waiting at the counter) | <c>Expired</c> | <c>Fulfilled</c>.</summary>
public sealed record KioskWantDto
{
    public int Id { get; init; }
    public string Game { get; init; } = "";
    public string GameName { get; init; } = "";
    public string Name { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? Number { get; init; }
    public string? ImageUri { get; init; }
    public string MatchSpecificity { get; init; } = "AnyPrinting";
    public string Finish { get; init; } = "Any";
    public string? MinCondition { get; init; }
    public decimal? MaxPrice { get; init; }
    public int DesiredQuantity { get; init; }
    public int FulfilledQuantity { get; init; }
    public int OnHoldQuantity { get; init; }
    public string Status { get; init; } = "Active";
    public string? Note { get; init; }
    /// <summary>On an add: it was on the list already, so its quantity went up instead.</summary>
    public bool Merged { get; init; }
}

/// <summary>What a customer wants of a card.</summary>
public record KioskWantRequest
{
    public string? MatchSpecificity { get; init; }
    public string? Finish { get; init; }
    public string? MinCondition { get; init; }
    public decimal? MaxPrice { get; init; }
    public int DesiredQuantity { get; init; } = 1;
    public string? Note { get; init; }
}

/// <summary>Add a card: one from the catalog (<see cref="Game"/> + <see cref="CardId"/> + its <see cref="Name"/>), or one
/// on show at the kiosk (<see cref="Key"/>). The server looks the rest up; it takes no card details from the kiosk.</summary>
public sealed record KioskWantAddRequest : KioskWantRequest
{
    public string? Key { get; init; }
    public string? Game { get; init; }
    public string? CardId { get; init; }
    public string? Name { get; init; }
}

/// <summary>Staff: the PIN to give a customer; null makes one up.</summary>
public sealed record CustomerKioskPinRequest(string? Pin = null);

/// <summary>The PIN just set, shown once.</summary>
public sealed record CustomerKioskPinDto(string Pin);

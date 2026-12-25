namespace OmniCard.Shared.Kiosk;

/// <summary>
/// The PIN a customer signs in to their account with at a kiosk, one row per customer who has one. A table of its own
/// rather than columns on <see cref="Sales.Customer"/>: a 4–6 digit PIN is quickly guessed from its hash, so SQL reports
/// and dashboard widgets may not read it (<c>DashboardSqlValidator.DeniedTables</c>), while they may read customers.
/// </summary>
public class CustomerKioskPin
{
    /// <summary>The customer (also the key). Deleting them deletes the PIN.</summary>
    public int CustomerId { get; set; }

    /// <summary>Salted PBKDF2 hash (the web PasswordHasher's format); never the PIN.</summary>
    public string PinHash { get; set; } = "";

    /// <summary>Wrong PINs in a row; back to 0 after a right one or a lock.</summary>
    public int FailedAttempts { get; set; }

    /// <summary>No sign-in until then, right PIN or not.</summary>
    public DateTime? LockedUntil { get; set; }

    public DateTime SetAt { get; set; }
}

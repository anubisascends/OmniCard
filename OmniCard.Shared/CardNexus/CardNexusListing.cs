namespace OmniCard.Shared.CardNexus;

/// <summary>
/// A lot the store sells on CardNexus: all its free copies, kept in step by the stock sync. One row per lot (unique), beside
/// whatever else the lot is listed on. No FK to the lot: when the lot goes, this row stays until CardNexus's line is gone too.
/// </summary>
public class CardNexusListing
{
    public const int MaxErrorLength = 500;

    public int Id { get; set; }
    public int LotId { get; set; }
    /// <summary>The line's key on CardNexus (<see cref="CardNexusCustomId"/>).</summary>
    public string CustomId { get; set; } = "";
    /// <summary>False = being taken off CardNexus; the row goes once that worked.</summary>
    public bool IsListed { get; set; } = true;

    /// <summary>The <see cref="CardNexusSettings"/> the line is on (no FK); null while it is on none.</summary>
    public int? SettingsId { get; set; }
    /// <summary>CardNexus's id of the line; null while there is none.</summary>
    public string? InventoryLineId { get; set; }

    /// <summary>What was listed (printing, finish, condition, language, grade). Another one needs another line.</summary>
    public string? Identity { get; set; }
    public long? CardNexusProductId { get; set; }
    public string? Finish { get; set; }
    public string? Language { get; set; }

    /// <summary>The store's own CardNexus price, in the seller's currency; null = OmniCard's price for the copy, converted.</summary>
    public decimal? Price { get; set; }
    /// <summary>What it should cost there: <see cref="Price"/>, or OmniCard's when last worked out (null = work it out).</summary>
    public decimal? TargetPrice { get; set; }
    /// <summary>The currency <see cref="TargetPrice"/> was worked out in. Another one than the account's = work it out again.</summary>
    public string? TargetCurrency { get; set; }
    /// <summary>What it costs there.</summary>
    public decimal? ListedPrice { get; set; }
    public string? ListedCurrency { get; set; }

    /// <summary>The copies CardNexus has as far as OmniCard knows: what was sent, less what sold there. The sync sends the
    /// difference to the free copies, never a total. Change it relatively, in SQL.</summary>
    public int LastSyncedQuantity { get; set; }
    public DateTime? LastSyncedAt { get; set; }

    /// <summary>Its line must be read from CardNexus before anything is sent: what is there isn't known.</summary>
    public bool NeedsCheck { get; set; }
    /// <summary>CardNexus had fewer copies than expected, so it probably sold some OmniCard has no order for yet (one that
    /// isn't paid, say). Nothing is offered again before this, or before that order comes in.</summary>
    public DateTime? SettleUntil { get; set; }

    /// <summary>CardNexus's code, or one of <see cref="CardNexusListingError"/>.</summary>
    public string? ErrorCode { get; set; }
    public string? Error { get; set; }
    public DateTime? NextAttemptAt { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>Why OmniCard itself couldn't list a copy.</summary>
public static class CardNexusListingError
{
    /// <summary>OmniCard doesn't know the product's TCGplayer id, which CardNexus finds products by.</summary>
    public const string NoProductId = "NO_PRODUCT_ID";
    /// <summary>CardNexus has no product with that id.</summary>
    public const string UnknownProduct = "UNKNOWN_PRODUCT";
    /// <summary>CardNexus's product doesn't come in the copy's finish.</summary>
    public const string NoFinish = "NO_FINISH";
    /// <summary>CardNexus doesn't take slabs of that grading company, or the grade is missing.</summary>
    public const string Grade = "GRADE";
    public const string NoPrice = "NO_PRICE";
    /// <summary>OmniCard's price can't be turned into the seller's currency now.</summary>
    public const string NoRate = "NO_RATE";
}

/// <summary>
/// Changes to lines written down before they are sent, with their idempotency key: when no answer comes, exactly the same
/// call is made again, so a stock change is never applied twice. Deleted once its outcome is known.
/// </summary>
public class CardNexusPush
{
    public int Id { get; set; }
    public int SettingsId { get; set; }
    public CardNexusPushKind Kind { get; set; }
    public string IdempotencyKey { get; set; } = "";
    /// <summary>The request's body.</summary>
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public enum CardNexusPushKind { Create, Update, Delete }

/// <summary>A full reconciliation: the whole CardNexus stock of an account replaced by OmniCard's.</summary>
public class CardNexusBulkJob
{
    public int Id { get; set; }
    public int SettingsId { get; set; }
    /// <summary>CardNexus's id of the job; null when it was never started.</summary>
    public string? JobId { get; set; }
    public CardNexusBulkJobStatus Status { get; set; }
    /// <summary>Started by the nightly schedule, not by someone.</summary>
    public bool IsNightly { get; set; }
    public string? StartedBy { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int Total { get; set; }
    public int Succeeded { get; set; }
    public int Failed { get; set; }
    public string? Error { get; set; }
    /// <summary>The lots sent, as a JSON array in the order of the file; null before and after the job runs.</summary>
    public string? RowsJson { get; set; }
    /// <summary>The rows CardNexus refused, as JSON.</summary>
    public string? ErrorsJson { get; set; }
}

public enum CardNexusBulkJobStatus { Pending, Processing, Completed, Failed }

/// <summary>How a listing is doing, as the SPA shows it.</summary>
public static class CardNexusListingStatus
{
    public const string Listed = "listed", Pending = "pending", SoldOut = "soldOut", Error = "error", Removing = "removing", NotConnected = "notConnected";

    public static string Of(CardNexusListing l) =>
        !l.IsListed ? Removing
        : l.ErrorCode is not null ? Error
        : l.SettingsId is null ? NotConnected
        : l.LastSyncedQuantity > 0 ? Listed
        // Synced before and nothing there now: no copy is free.
        : l.LastSyncedAt is not null && !l.NeedsCheck ? SoldOut
        : Pending;
}

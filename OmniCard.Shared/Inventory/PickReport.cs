namespace OmniCard.Shared.Inventory;

/// <summary>Where a <see cref="PickReport"/> stands: nothing checked yet, some lines checked, or every line.</summary>
public enum PickReportStatus
{
    Open,
    PartiallyVerified,
    Completed,
}

/// <summary>What became of one line of a <see cref="PickReport"/>.</summary>
public enum PickLineOutcome
{
    /// <summary>Not checked yet.</summary>
    Pending,

    /// <summary>Checked: OmniCard moved the copies to <see cref="PickReportLine.DestinationLocationId"/>.</summary>
    Moved,

    /// <summary>Checked: the copies had already been moved (on another screen) and the place they are in was confirmed.</summary>
    Confirmed,

    /// <summary>Checked: left where they were, or gone (sold, removed) before the move.</summary>
    Skipped,
}

/// <summary>
/// A pick report: copies picked from Reports ▸ Stock aging to move somewhere else, printed with a tick-box per line
/// and a barcode of <see cref="Code"/>, then opened again (code typed or scanned) to check each line off and record
/// where it went. Lines snapshot what they were when printed; the lots may move, sell or go later (no foreign keys).
/// </summary>
public class PickReport
{
    public const int MaxNoteLength = 500;

    public int Id { get; set; }

    /// <summary>The short code printed and scanned (<c>PK-7KQ2MX</c>), unique.</summary>
    public string Code { get; set; } = "";

    public PickReportStatus Status { get; set; }

    /// <summary>The site picked in the top bar when it was made (null = every site the maker could read).</summary>
    public int? SiteId { get; set; }

    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";

    /// <summary>When the last line was checked off (null while any line is pending).</summary>
    public DateTime? CompletedAt { get; set; }

    public List<PickReportLine> Lines { get; set; } = [];
}

/// <summary>One lot's copies on a <see cref="PickReport"/>: what and where they were when printed, then what became of them.</summary>
public class PickReportLine
{
    public int Id { get; set; }
    public int PickReportId { get; set; }
    public int Position { get; set; }

    /// <summary>The lot the copies were in (no foreign key: it may be gone).</summary>
    public int LotId { get; set; }
    public int ProductId { get; set; }
    public ProductCategory Category { get; set; }
    /// <summary>The product's game; null for a general retail product (no game).</summary>
    public Shared.Cards.CardGame? Game { get; set; }
    public string ProductName { get; set; } = "";
    public string? SetCode { get; set; }
    public string? CollectorNumber { get; set; }
    public string? Condition { get; set; }
    public bool Foil { get; set; }

    /// <summary>The copies to move: the lot's unlisted copies when printed.</summary>
    public int Quantity { get; set; }

    /// <summary>How many days the copies had been in stock when printed.</summary>
    public int DaysAging { get; set; }

    public int? SourceLocationId { get; set; }
    public string? SourceLocationName { get; set; }
    public string? SourceSection { get; set; }
    public int? SourcePage { get; set; }
    public int? SourceSlot { get; set; }

    /// <summary>The site the copies were at (the lot's location's; no location = the default site). Who can read the
    /// report goes by these.</summary>
    public int SourceSiteId { get; set; }

    public PickLineOutcome Outcome { get; set; }
    public int? DestinationLocationId { get; set; }
    public string? DestinationLocationName { get; set; }
    public string? DestinationSection { get; set; }

    /// <summary>The lot the copies are in after the move: <see cref="LotId"/>, or the lot split off for them when only
    /// some of the lot's copies moved.</summary>
    public int? MovedLotId { get; set; }

    /// <summary>How many copies were moved (may be fewer than <see cref="Quantity"/> when some were sold or reserved since).</summary>
    public int? MovedQuantity { get; set; }

    public DateTime? VerifiedAt { get; set; }
    public int? VerifiedByUserId { get; set; }
    public string? VerifiedByName { get; set; }

    public bool IsVerified => Outcome != PickLineOutcome.Pending;
}

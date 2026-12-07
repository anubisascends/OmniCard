using OmniCard.Shared.Sites;

namespace OmniCard.Shared.Kiosk;

/// <summary>
/// A device an administrator turned into a customer kiosk. The device carries a kiosk-only cookie naming
/// this row; revoking the row (<see cref="RevokedAt"/>) locks the device out on its next request.
/// </summary>
public class KioskDevice
{
    public const int MaxNameLength = 60;

    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    /// <summary>The <see cref="Site"/> the kiosk stands in: customers browse the kiosk locations of this
    /// site, and their pick lists become orders here.</summary>
    public int SiteId { get; set; } = Site.DefaultSiteId;

    /// <summary>Lets this kiosk's customers also search the kiosk locations of other sites and hold
    /// cards there (the counter's pick list says which site each copy is in).</summary>
    public bool SearchOtherSites { get; set; }
}

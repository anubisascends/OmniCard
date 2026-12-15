using OmniCard.Shared.Sites;

namespace OmniCard.Shared.Sales;

/// <summary>
/// A browser an admin has made a register: the counter's PC or tablet. Only a register shows the PIN pad, takes a
/// PIN sign-in and takes a manager's PIN approval, so a short PIN is never a way in from anywhere else. The browser
/// carries a long-lived register cookie naming this row; revoking the row ends it.
/// </summary>
public class RegisterDevice
{
    public const int MaxNameLength = 60;

    public int Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary>The <see cref="Site"/> the register stands in (the counter opens at it).</summary>
    public int SiteId { get; set; } = Site.DefaultSiteId;

    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

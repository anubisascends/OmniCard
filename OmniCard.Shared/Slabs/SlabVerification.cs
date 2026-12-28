namespace OmniCard.Shared.Slabs;

/// <summary>Checks certification numbers with one grading company. Another company's service plugs in as one more
/// implementation; <c>SlabVerificationService</c> picks by <see cref="Company"/>.</summary>
public interface ISlabVerificationProvider
{
    GradingCompany Company { get; }

    /// <summary>Whether it has what it needs to ask (a saved token).</summary>
    bool IsConfigured { get; }

    /// <summary>Looks the certificate up. Null when the company doesn't know it (or it was deactivated).</summary>
    /// <exception cref="SlabVerificationException">It couldn't be asked: no token, refused, rate-limited or unreachable.</exception>
    Task<SlabVerificationResult?> VerifyCertAsync(string certNumber, CancellationToken ct);

    /// <summary>The company's pictures of the slab, front first; empty when it has none.</summary>
    /// <exception cref="SlabVerificationException">As <see cref="VerifyCertAsync"/>.</exception>
    Task<IReadOnlyList<string>> GetImageUrlsAsync(string certNumber, CancellationToken ct);
}

/// <summary>A certificate as the grading company describes it, in the same shape for every company.</summary>
public sealed record SlabVerificationResult
{
    public GradingCompany Company { get; init; }
    public string CertNumber { get; init; } = "";
    public int? SpecId { get; init; }
    /// <summary>The grade as text ("10", "1.5", "Authentic").</summary>
    public string? Grade { get; init; }
    /// <summary>The label's wording ("GEM MT 10").</summary>
    public string? GradeDescription { get; init; }
    /// <summary>The card (PSA's "Subject").</summary>
    public string? CardName { get; init; }
    /// <summary>The set (PSA's "Brand").</summary>
    public string? SetName { get; init; }
    public string? Category { get; init; }
    public string? Year { get; init; }
    public string? CardNumber { get; init; }
    public string? Variety { get; init; }
    public string? LabelType { get; init; }
    public bool IsPsaDna { get; init; }
    public bool IsDualCert { get; init; }
    public string? AutographGrade { get; init; }
    public int? TotalPopulation { get; init; }
    public int? PopulationHigher { get; init; }
    /// <summary>The certificate's state when the company reports one; <see cref="HasStatusWarning"/> flags one to look into.</summary>
    public string? ItemStatus { get; init; }
    public DateTime VerifiedAt { get; init; }
    /// <summary>Pictures of the slab; null = never asked for, empty = none.</summary>
    public IReadOnlyList<string>? ImageUrls { get; init; }

    /// <summary>The status says something other than a certificate in good standing.</summary>
    public bool HasStatusWarning => ItemStatus is { Length: > 0 } status
        && !status.Contains("active", StringComparison.OrdinalIgnoreCase)
        && !status.Equals("valid", StringComparison.OrdinalIgnoreCase)
        && !status.Equals("certified", StringComparison.OrdinalIgnoreCase)
        && !status.Equals("graded", StringComparison.OrdinalIgnoreCase)
        || ItemStatus?.Contains("inactive", StringComparison.OrdinalIgnoreCase) == true
        || ItemStatus?.Contains("deactivated", StringComparison.OrdinalIgnoreCase) == true;
}

public enum SlabVerificationError
{
    NotConfigured,
    /// <summary>401/403: the token is wrong or expired.</summary>
    Unauthorized,
    /// <summary>401/403 from the web firewall in front of the company's service, which never looked at the token.</summary>
    Blocked,
    /// <summary>429: the day's calls are used up.</summary>
    RateLimited,
    /// <summary>No usable answer (network, 5xx, an unexpected reply).</summary>
    Unavailable,
}

public sealed class SlabVerificationException(SlabVerificationError error, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public SlabVerificationError Error { get; } = error;
    /// <summary>What the company really answered ("HTTP 401: Authorization has been denied"), to show beside the
    /// explanation; null when it didn't answer. Never holds the token.</summary>
    public string? Detail { get; init; }
}

/// <summary>A grading company's last answer about a certificate, kept so looking at it again costs no call.</summary>
public class SlabCertCache
{
    public int Id { get; set; }
    public GradingCompany Company { get; set; }
    public string CertNumber { get; set; } = "";
    /// <summary>False when the company said there is no such certificate.</summary>
    public bool Found { get; set; }
    /// <summary>The <see cref="SlabVerificationResult"/> as JSON (null when not found).</summary>
    public string? ResultJson { get; set; }
    public DateTime FetchedAt { get; set; }
}

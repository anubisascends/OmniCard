namespace OmniCard.CardNexus;

/// <summary>The <c>CardNexus</c> configuration section. The defaults are right for a store; tests point
/// <see cref="BaseUrl"/> elsewhere.</summary>
public sealed class CardNexusApiOptions
{
    public const string Section = "CardNexus";

    public string BaseUrl { get; set; } = "https://public-api.cardnexus.com/v1";

    /// <summary>Tries after the first one (CardNexus asks for at most about three).</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>The first wait when CardNexus names none; it doubles from there, with jitter.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>A longer <c>Retry-After</c> isn't waited for (some limits reset on the hour): the call fails with it.</summary>
    public TimeSpan MaxRetryAfter { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(30);
}

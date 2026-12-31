using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OmniCard.CardNexus;

/// <summary>Checks that a webhook was signed by CardNexus (through Svix): HMAC-SHA256 over <c>id.timestamp.body</c>, keyed
/// with the endpoint's secret.</summary>
public static class CardNexusWebhookVerifier
{
    public const string IdHeader = "webhook-id";
    public const string TimestampHeader = "webhook-timestamp";
    public const string SignatureHeader = "webhook-signature";

    /// <summary>A delivery signed longer ago (or further ahead) than this is refused: it may be an old one played again.</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    private const string SecretPrefix = "whsec_";
    private const string Version = "v1,";

    /// <summary>The key a signing secret (<c>whsec_</c> + base64) stands for; null when it isn't one.</summary>
    public static byte[]? KeyOf(string secret)
    {
        if (!secret.StartsWith(SecretPrefix, StringComparison.Ordinal)) return null;
        try
        {
            var key = Convert.FromBase64String(secret[SecretPrefix.Length..]);
            return key.Length > 0 ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="timestamp"/> (epoch seconds) is close enough to <paramref name="now"/>.</summary>
    public static bool IsRecent(string? timestamp, DateTimeOffset now) =>
        long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
        && Math.Abs((decimal)now.ToUnixTimeSeconds() - seconds) <= (decimal)Tolerance.TotalSeconds;

    /// <summary>Whether one of the <paramref name="signatures"/> (<c>v1,…</c>, separated by spaces: there are two while a
    /// secret is being replaced) is <paramref name="secret"/>'s over the raw <paramref name="body"/>.</summary>
    public static bool IsSignedWith(string secret, string? id, string? timestamp, ReadOnlySpan<byte> body, string? signatures)
    {
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(timestamp) || string.IsNullOrEmpty(signatures) || KeyOf(secret) is not { } key)
            return false;
        var expected = Encoding.ASCII.GetBytes(Sign(key, id, timestamp, body));
        var valid = false;
        foreach (var signature in signatures.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            valid |= CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(signature));
        return valid;
    }

    internal static string Sign(byte[] key, string id, string timestamp, ReadOnlySpan<byte> body)
    {
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
        hmac.AppendData(Encoding.UTF8.GetBytes($"{id}.{timestamp}."));
        hmac.AppendData(body);
        return Version + Convert.ToBase64String(hmac.GetHashAndReset());
    }
}

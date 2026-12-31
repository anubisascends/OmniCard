using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace OmniCard.CardNexus;

/// <summary>Encrypts the CardNexus secrets with the server's DataProtection keys, and makes the form of them that may be shown.</summary>
public sealed class CardNexusSecretProtector(IDataProtectionProvider provider, ILogger<CardNexusSecretProtector> logger)
{
    private const string Dots = "••••";
    private static readonly string[] Prefixes = ["cnk_live_", "whsec_"];
    private readonly IDataProtector _protector = provider.CreateProtector("OmniCard.CardNexus.Secrets.v1");

    public string Protect(string secret) => _protector.Protect(secret);

    /// <summary>Null when there is none, or when it can't be decrypted (another server's keys, or keys that were lost).</summary>
    public string? Unprotect(string? encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return null;
        try
        {
            return _protector.Unprotect(encrypted);
        }
        catch (CryptographicException ex)
        {
            logger.LogWarning(ex, "A saved CardNexus secret can't be decrypted; it has to be entered again");
            return null;
        }
    }

    /// <summary>"cnk_live_••••1234". A short or unreadable secret shows nothing of itself.</summary>
    public static string Mask(string? secret)
    {
        if (secret is null) return Dots;
        var prefix = Prefixes.FirstOrDefault(p => secret.StartsWith(p, StringComparison.Ordinal)) ?? "";
        return prefix + Dots + (secret.Length - prefix.Length >= 12 ? secret[^4..] : "");
    }

    /// <summary>Nothing typed, or the masked form sent back: the saved secret stays.</summary>
    public static bool IsPlaceholder(string? input) => string.IsNullOrWhiteSpace(input) || input.Contains('•');
}

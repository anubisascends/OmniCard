using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>
/// Checks eBay's notifications: the endpoint challenge (<see cref="ChallengeResponse"/>) and the <c>X-EBAY-SIGNATURE</c>
/// header on each POST: base64 JSON <c>{ alg, kid, signature, digest }</c>, an ECDSA signature (DER, base64) of the raw
/// body made with the key eBay serves at <c>public_key/{kid}</c>. Keys are cached for an hour, as eBay asks.
/// </summary>
public sealed class EbayNotificationVerifier(IEbayNotificationClient client, TimeProvider time)
{
    private static readonly TimeSpan KeyLifetime = TimeSpan.FromHours(1);
    private readonly Dictionary<string, (EbayPublicKey Key, DateTimeOffset Fetched)> _keys = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    /// <summary>The hex SHA-256 of challenge code + verification token + endpoint, in that order (eBay's rule).</summary>
    public static string ChallengeResponse(string challengeCode, string verificationToken, string endpoint)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(challengeCode + verificationToken + endpoint));
        return Convert.ToHexStringLower(hash);
    }

    public sealed record SignatureHeader(string KeyId, string Signature, string? Algorithm, string? Digest);

    /// <summary>The decoded <c>X-EBAY-SIGNATURE</c> header, or null when it isn't one.</summary>
    public static SignatureHeader? ParseHeader(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(header.Trim()));
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            var kid = r.Str("kid");
            var signature = r.Str("signature");
            return string.IsNullOrEmpty(kid) || string.IsNullOrEmpty(signature)
                ? null
                : new SignatureHeader(kid, signature, r.Str("alg"), r.Str("digest"));
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="body"/> carries a valid eBay signature.</summary>
    public async Task<bool> VerifyAsync(byte[] body, string? signatureHeader, CancellationToken ct = default)
    {
        var header = ParseHeader(signatureHeader);
        if (header is null) return false;
        var key = await KeyAsync(header.KeyId, ct);
        return key is not null && Verify(body, header, key);
    }

    /// <summary>The pure check: <paramref name="body"/> against the header's signature with <paramref name="key"/>.</summary>
    public static bool Verify(byte[] body, SignatureHeader header, EbayPublicKey key)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(Pem(key.Key));
            var signature = Convert.FromBase64String(header.Signature);
            var digest = (header.Digest ?? key.Digest ?? "SHA1").ToUpperInvariant() switch
            {
                "SHA256" or "SHA-256" => HashAlgorithmName.SHA256,
                "SHA384" or "SHA-384" => HashAlgorithmName.SHA384,
                "SHA512" or "SHA-512" => HashAlgorithmName.SHA512,
                _ => HashAlgorithmName.SHA1,
            };
            return ecdsa.VerifyData(body, signature, digest, DSASignatureFormat.Rfc3279DerSequence)
                || ecdsa.VerifyData(body, signature, digest, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>eBay serves the key as a PEM whose line breaks may be missing.</summary>
    private static string Pem(string key)
    {
        const string begin = "-----BEGIN PUBLIC KEY-----", end = "-----END PUBLIC KEY-----";
        var body = key.Replace(begin, "").Replace(end, "").Replace("\\n", "").Replace("\n", "").Replace("\r", "").Trim();
        return $"{begin}\n{body}\n{end}";
    }

    private async Task<EbayPublicKey?> KeyAsync(string keyId, CancellationToken ct)
    {
        lock (_lock)
            if (_keys.TryGetValue(keyId, out var cached) && time.GetUtcNow() - cached.Fetched < KeyLifetime)
                return cached.Key;
        var result = await client.GetPublicKeyAsync(keyId, ct);
        if (!result.Ok || result.Value is null) return null;
        lock (_lock)
            _keys[keyId] = (result.Value, time.GetUtcNow());
        return result.Value;
    }
}

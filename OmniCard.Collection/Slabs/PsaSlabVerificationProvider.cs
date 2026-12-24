using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Slabs;

namespace OmniCard.Collection.Slabs;

/// <summary>PSA's public API (<c>api.psacard.com/publicapi</c>), called with the store's own Bearer token. The token is
/// in the encrypted <see cref="ICredentialStore"/>, like eBay's, and is never logged.</summary>
public sealed class PsaSlabVerificationProvider(
    IHttpClientFactory httpClientFactory, ICredentialStore credentials, ILogger<PsaSlabVerificationProvider> logger,
    TimeProvider? clock = null) : ISlabVerificationProvider
{
    public const string TokenKey = "OmniCard_Psa_ApiToken";
    private const string BaseUrl = "https://api.psacard.com/publicapi/cert/";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public GradingCompany Company => GradingCompany.Psa;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(credentials.Get(TokenKey));

    public async Task<SlabVerificationResult?> VerifyCertAsync(string certNumber, CancellationToken ct)
    {
        using var doc = await GetAsync($"GetByCertNumber/{Uri.EscapeDataString(certNumber)}", ct);
        return doc is null ? null : ReadCert(doc.RootElement, certNumber, (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime);
    }

    public async Task<IReadOnlyList<string>> GetImageUrlsAsync(string certNumber, CancellationToken ct)
    {
        using var doc = await GetAsync($"GetImagesByCertNumber/{Uri.EscapeDataString(certNumber)}", ct);
        return doc is null ? [] : ReadImages(doc.RootElement);
    }

    /// <summary>The reply as JSON, or null when PSA has nothing for the number.</summary>
    private async Task<JsonDocument?> GetAsync(string path, CancellationToken ct)
    {
        var token = credentials.Get(TokenKey);
        if (string.IsNullOrWhiteSpace(token))
            throw new SlabVerificationException(SlabVerificationError.NotConfigured, "Add a PSA API token in Settings first.");

        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            using var client = httpClientFactory.CreateClient();
            using var response = await client.SendAsync(request, timeout.Token);
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    throw new SlabVerificationException(SlabVerificationError.Unauthorized,
                        "PSA refused the API token. It may have expired: get a new one and save it in Settings.");
                case HttpStatusCode.TooManyRequests:
                    throw RateLimited();
                case HttpStatusCode.NotFound or HttpStatusCode.NoContent:
                    return null;
            }
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("PSA answered {Status} for {Path}", (int)response.StatusCode, path);
                throw new SlabVerificationException(SlabVerificationError.Unavailable,
                    $"PSA couldn't answer ({(int)response.StatusCode}). Try again later.");
            }
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            return string.IsNullOrWhiteSpace(body) ? null : JsonDocument.Parse(body);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            logger.LogWarning(ex, "Asking PSA for {Path} failed", path);
            throw new SlabVerificationException(SlabVerificationError.Unavailable, "PSA couldn't be reached. Try again later.", ex);
        }
    }

    private static SlabVerificationException RateLimited() => new(SlabVerificationError.RateLimited,
        "PSA's daily limit of look-ups has been reached. Try again tomorrow, or enter the grade by hand.");

    /// <summary>The certificate in a reply; null when it holds none (PSA answers 200 with an empty certificate or a
    /// "no data" message for a number it doesn't know).</summary>
    internal static SlabVerificationResult? ReadCert(JsonElement root, string certNumber, DateTime now)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (Text(root, "ServerMessage") is { } message && Mentions(message, "limit", "quota", "exceeded"))
            throw RateLimited();

        var dna = Child(root, "DNACert");
        if (Child(root, "PSACert") is { } cert && (Text(cert, "CertNumber") ?? Text(cert, "Subject") ?? Text(cert, "CardGrade")) is not null)
        {
            var cardGrade = Text(cert, "CardGrade");
            var wording = Text(cert, "GradeDescription");
            var (grade, description) = Grades(cardGrade, wording);
            return new SlabVerificationResult
            {
                Company = GradingCompany.Psa,
                CertNumber = certNumber,
                SpecId = Number(cert, "SpecID") is > 0 and var spec ? spec : null,
                Grade = grade,
                GradeDescription = description,
                CardName = Text(cert, "Subject"),
                SetName = Text(cert, "Brand"),
                Category = Text(cert, "Category"),
                Year = Text(cert, "Year"),
                CardNumber = Text(cert, "CardNumber"),
                Variety = Text(cert, "Variety"),
                LabelType = Text(cert, "LabelType"),
                IsPsaDna = Flag(cert, "IsPSADNA"),
                IsDualCert = Flag(cert, "IsDualCert"),
                AutographGrade = Text(cert, "AutographGrade") ?? (dna is { } d ? Text(d, "SignatureGrade") : null),
                TotalPopulation = Number(cert, "TotalPopulation"),
                PopulationHigher = Number(cert, "PopulationHigher"),
                ItemStatus = Text(cert, "ItemStatus"),
                VerifiedAt = now,
            };
        }

        // An autograph certificate (PSA/DNA) of a card that wasn't graded.
        if (dna is { } signed && (Text(signed, "CertNumber") ?? Text(signed, "ItemDescription")) is not null)
            return new SlabVerificationResult
            {
                Company = GradingCompany.Psa,
                CertNumber = certNumber,
                Grade = "Authentic",
                GradeDescription = Text(signed, "AuthenticationResult") ?? "Authentic",
                CardName = Text(signed, "ItemDescription"),
                IsPsaDna = true,
                AutographGrade = Text(signed, "SignatureGrade"),
                VerifiedAt = now,
            };
        return null;
    }

    /// <summary>PSA splits a grade over two fields, and which holds the number varies ("GEM MT 10" + "GEM MT", or "10" +
    /// "GEM MT"): the number (or the word, "Authentic") and the full wording.</summary>
    private static (string? Grade, string? Description) Grades(string? cardGrade, string? wording)
    {
        var value = SlabExtensions.ParseGradeValue(cardGrade) ?? SlabExtensions.ParseGradeValue(wording);
        if (value is not { } number)
        {
            var word = cardGrade ?? wording;
            return (word is { Length: > SlabInfo.MaxGradeLength } ? word[..SlabInfo.MaxGradeLength].Trim() : word, wording ?? cardGrade);
        }
        var grade = number.ToString("0.#", CultureInfo.InvariantCulture);
        var description = new[] { cardGrade, wording }.FirstOrDefault(t => t is not null && SlabExtensions.ParseGradeValue(t) is not null && t.Any(char.IsLetter))
            ?? (wording is null ? grade : $"{wording} {grade}");
        return (grade, description);
    }

    /// <summary>The picture links in a reply, front first. The reply's shape isn't documented, so any object with an https
    /// link in it counts.</summary>
    internal static IReadOnlyList<string> ReadImages(JsonElement root)
    {
        var found = new List<(bool Front, string Url)>();
        void Visit(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Array)
                foreach (var item in e.EnumerateArray()) Visit(item);
            else if (e.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in e.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String
                        && Uri.TryCreate(p.Value.GetString(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                        found.Add((Flag(e, "IsFrontImage") || p.Name.Contains("front", StringComparison.OrdinalIgnoreCase), uri.ToString()));
                    else
                        Visit(p.Value);
            }
        }
        Visit(root);
        return found.OrderByDescending(f => f.Front).Select(f => f.Url).Distinct().Take(4).ToList();
    }

    private static bool Mentions(string text, params string[] words) =>
        words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    private static JsonElement? Find(JsonElement e, string name)
    {
        foreach (var p in e.EnumerateObject())
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    private static JsonElement? Child(JsonElement e, string name) =>
        Find(e, name) is { ValueKind: JsonValueKind.Object } child ? child : null;

    private static string? Text(JsonElement e, string name) => Find(e, name) switch
    {
        { ValueKind: JsonValueKind.String } s when s.GetString()?.Trim() is { Length: > 0 } text => text,
        { ValueKind: JsonValueKind.Number } n => n.GetRawText(),
        _ => null,
    };

    private static int? Number(JsonElement e, string name) =>
        int.TryParse(Text(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : null;

    private static bool Flag(JsonElement e, string name) => Find(e, name) is { ValueKind: JsonValueKind.True };
}

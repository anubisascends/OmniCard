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
    private const int MaxDetailLength = 200;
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

    /// <summary>The token itself out of what was pasted: without a header name, a leading "Bearer" or quotes around it.</summary>
    public static string CleanToken(string? pasted)
    {
        var token = (pasted ?? "").Trim();
        string before;
        do
        {
            before = token;
            token = token.Trim().Trim('"', '\'', '`', '\u201C', '\u201D', '\u2018', '\u2019').Trim();
            if (token.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase)) token = token["Authorization:".Length..];
            if (token.Equals("Bearer", StringComparison.OrdinalIgnoreCase)) token = "";
            else if (token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) token = token["Bearer ".Length..];
        } while (token != before);
        return token;
    }

    /// <summary>The reply as JSON, or null when PSA has nothing for the number.</summary>
    private async Task<JsonDocument?> GetAsync(string path, CancellationToken ct)
    {
        // Cleaned here too: one saved before CleanToken existed may have its quotes.
        var token = CleanToken(credentials.Get(TokenKey));
        if (string.IsNullOrWhiteSpace(token))
            throw new SlabVerificationException(SlabVerificationError.NotConfigured, "Add a PSA API token in Settings first.");

        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("bearer", token); // lower case, as PSA documents it
        request.Headers.UserAgent.ParseAdd("OmniCard/1.0");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            using var client = httpClientFactory.CreateClient();
            using var response = await client.SendAsync(request, timeout.Token);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent) return null;
            if (!response.IsSuccessStatusCode)
            {
                var detail = Describe(response, await response.Content.ReadAsStringAsync(timeout.Token), token);
                logger.LogWarning("PSA refused {Path}: {Detail}", path, detail);
                throw Refused(response, detail);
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

    private static SlabVerificationException Refused(HttpResponseMessage response, string detail) => response.StatusCode switch
    {
        HttpStatusCode.TooManyRequests => RateLimited(detail),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden when IsFirewall(response) => new(SlabVerificationError.Blocked,
            "PSA's website protection blocked this server before PSA saw the token. A new token won't help: try again later.") { Detail = detail },
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(SlabVerificationError.Unauthorized,
            "PSA refused the API token. It may have expired: get a new one and save it in Settings.") { Detail = detail },
        // PSA's documentation: "Usually, a response code of 500 will indicate invalid credentials", but it can be an outage too.
        HttpStatusCode.InternalServerError => new(SlabVerificationError.Unavailable,
            "PSA answered with an error (500). It does that when it's down, and for a wrong token: if it goes on, save a new token in Settings.") { Detail = detail },
        _ => new(SlabVerificationError.Unavailable, $"PSA couldn't answer ({(int)response.StatusCode}). Try again later.") { Detail = detail },
    };

    private static SlabVerificationException RateLimited(string? detail = null) => new(SlabVerificationError.RateLimited,
        "PSA's daily limit of look-ups has been reached. Try again tomorrow, or enter the grade by hand.") { Detail = detail };

    /// <summary>Whether Cloudflare, in front of PSA's API, answered with its own page. PSA's API answers in JSON.</summary>
    private static bool IsFirewall(HttpResponseMessage response) =>
        response.Headers.Contains("cf-mitigated") || response.Content.Headers.ContentType?.MediaType == "text/html";

    /// <summary>The status and PSA's own message, short and without the token. A web page is left out.</summary>
    private static string Describe(HttpResponseMessage response, string body, string token)
    {
        var status = $"HTTP {(int)response.StatusCode}";
        string? message = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            message = doc.RootElement.ValueKind switch
            {
                JsonValueKind.String => doc.RootElement.GetString(),
                JsonValueKind.Object => Text(doc.RootElement, "ServerMessage") ?? Text(doc.RootElement, "Message") ?? Text(doc.RootElement, "error"),
                _ => null,
            };
        }
        catch (JsonException) { }
        if (string.IsNullOrWhiteSpace(message)) return IsFirewall(response) ? $"{status} (a web page, not PSA's API)" : status;
        message = string.Join(' ', message.Replace(token, "•••").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return $"{status}: {(message.Length > MaxDetailLength ? message[..MaxDetailLength] + "…" : message)}";
    }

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

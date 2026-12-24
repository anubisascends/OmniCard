using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Slabs;

namespace OmniCard.Collection.Slabs;

/// <summary>A look-up's outcome; <see cref="Result"/> is null when the company knows no such certificate.</summary>
public sealed record SlabLookup(SlabVerificationResult? Result, bool FromCache);

/// <summary>
/// Looks certificates up through the grading companies' <see cref="ISlabVerificationProvider"/>s and keeps the answers in
/// the store (<see cref="SlabCertCache"/>), because the free API allows few calls a day. One certificate is asked for once
/// at a time, however many people scan it. A singleton.
/// </summary>
public sealed class SlabVerificationService(
    IDbContextFactory<OmniCardDbContext> dbFactory, IEnumerable<ISlabVerificationProvider> providers,
    SlabSettingsService settings, TimeProvider? clock = null)
{
    /// <summary>A "no such certificate" is asked again sooner: PSA adds new ones every day.</summary>
    private static readonly TimeSpan NotFoundLifetime = TimeSpan.FromHours(12);
    /// <summary>Pressing Re-verify twice in a row is one call.</summary>
    private static readonly TimeSpan RefreshPause = TimeSpan.FromSeconds(10);

    private readonly Dictionary<GradingCompany, ISlabVerificationProvider> _providers = providers.ToDictionary(p => p.Company);
    private readonly ConcurrentDictionary<(GradingCompany, string, bool Images), Lazy<Task<SlabVerificationResult?>>> _inFlight = new();

    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public ISlabVerificationProvider? ProviderFor(GradingCompany company) => _providers.GetValueOrDefault(company);

    /// <exception cref="SlabVerificationException">The company couldn't be asked.</exception>
    public async Task<SlabLookup> VerifyAsync(GradingCompany company, string certNumber, bool refresh, CancellationToken ct)
    {
        var provider = Provider(company);
        if (Load(company, certNumber) is { } kept)
        {
            var age = Now - kept.FetchedAt;
            var lifetime = refresh ? RefreshPause : kept.Found ? TimeSpan.FromDays(settings.Get().CacheDays) : NotFoundLifetime;
            if (age < lifetime) return new SlabLookup(ReadResult(kept.ResultJson), FromCache: true);
        }
        // The shared call isn't tied to one caller: another may be waiting for the same answer.
        var result = await Once((company, certNumber, false), async () =>
        {
            var fresh = await provider.VerifyCertAsync(certNumber, CancellationToken.None);
            // Pictures don't change: keep the ones already found.
            if (fresh is not null && Cached(company, certNumber)?.ImageUrls is { } images) fresh = fresh with { ImageUrls = images };
            Store(company, certNumber, fresh);
            return fresh;
        }).WaitAsync(ct);
        return new SlabLookup(result, FromCache: false);
    }

    /// <summary>What the company last said about a certificate, however old; null when it was never found.</summary>
    public SlabVerificationResult? Cached(GradingCompany company, string certNumber) =>
        ReadResult(Load(company, certNumber)?.ResultJson);

    /// <summary>The slab's pictures, asked for once and kept.</summary>
    /// <exception cref="SlabVerificationException">The company couldn't be asked.</exception>
    public async Task<IReadOnlyList<string>> ImagesAsync(GradingCompany company, string certNumber, CancellationToken ct)
    {
        var provider = Provider(company);
        if (Cached(company, certNumber)?.ImageUrls is { } known) return known;
        var result = await Once((company, certNumber, true), async () =>
        {
            var images = await provider.GetImageUrlsAsync(certNumber, CancellationToken.None);
            var cert = Cached(company, certNumber);
            if (cert is null) return new SlabVerificationResult { ImageUrls = images };
            cert = cert with { ImageUrls = images };
            Store(company, certNumber, cert, keepAge: true);
            return cert;
        }).WaitAsync(ct);
        return result?.ImageUrls ?? [];
    }

    /// <summary>Asks the company about a certificate without keeping the answer, to see whether the token works.</summary>
    /// <exception cref="SlabVerificationException">It doesn't.</exception>
    public Task TestAsync(GradingCompany company, CancellationToken ct) => Provider(company).VerifyCertAsync(SampleCert, ct);

    /// <summary>A number to test with; whether PSA knows it doesn't matter, only that it answers.</summary>
    public const string SampleCert = "10000001";

    private ISlabVerificationProvider Provider(GradingCompany company)
    {
        var provider = ProviderFor(company) ?? throw new SlabVerificationException(SlabVerificationError.NotConfigured,
            $"{GradingCompanies.Label(company)} certificates can't be checked automatically. Enter the grade by hand.");
        return provider.IsConfigured ? provider : throw new SlabVerificationException(SlabVerificationError.NotConfigured,
            $"Add a {GradingCompanies.Label(company)} API token in Settings first.");
    }

    private async Task<SlabVerificationResult?> Once((GradingCompany, string, bool) key, Func<Task<SlabVerificationResult?>> call)
    {
        var mine = new Lazy<Task<SlabVerificationResult?>>(() => Task.Run(call));
        var running = _inFlight.GetOrAdd(key, mine);
        try
        {
            return await running.Value;
        }
        finally
        {
            _inFlight.TryRemove(new(key, running));
        }
    }

    private SlabCertCache? Load(GradingCompany company, string certNumber)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.SlabCertCaches.AsNoTracking().FirstOrDefault(c => c.Company == company && c.CertNumber == certNumber);
    }

    private void Store(GradingCompany company, string certNumber, SlabVerificationResult? result, bool keepAge = false)
    {
        using var ctx = dbFactory.CreateDbContext();
        var row = ctx.SlabCertCaches.FirstOrDefault(c => c.Company == company && c.CertNumber == certNumber);
        if (row is null)
            ctx.SlabCertCaches.Add(row = new SlabCertCache { Company = company, CertNumber = certNumber });
        row.Found = result is not null;
        row.ResultJson = result is null ? null : JsonSerializer.Serialize(result);
        if (!keepAge || row.Id == 0) row.FetchedAt = Now;
        ctx.SaveChanges();
    }

    /// <summary>Reads a stored result; null for null or unreadable JSON.</summary>
    public static SlabVerificationResult? ReadResult(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<SlabVerificationResult>(json); }
        catch (JsonException) { return null; }
    }

    public static string WriteResult(SlabVerificationResult result) => JsonSerializer.Serialize(result);
}

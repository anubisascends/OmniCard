using OmniCard.Collection.Slabs;
using OmniCard.Data;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Web.BuyLists;

namespace OmniCard.Tests.Services.Slabs;

/// <summary>The kept answers: how long they last, that nobody asks PSA twice for the same thing, and Re-verify.</summary>
public sealed class SlabVerificationServiceTests : IDisposable
{
    private const string Cert = "12345678";
    private readonly BuyListFixture _store = new();
    private readonly SlabTestData _data = new();
    private readonly FakeSlabProvider _psa = new();
    private readonly ManualClock _clock = new();
    private readonly SlabVerificationService _service;

    public SlabVerificationServiceTests()
    {
        _data.Settings.Save(new SlabSettings { CacheDays = 7 });
        _service = new SlabVerificationService(_store.Factory, [_psa], _data.Settings, _clock);
        _psa.Certs[Cert] = new SlabVerificationResult { CertNumber = Cert, Grade = "9", CardName = "PIKACHU" };
    }

    public void Dispose()
    {
        _store.Dispose();
        _data.Dispose();
    }

    private Task<SlabLookup> Verify(bool refresh = false, string cert = Cert) => _service.VerifyAsync(GradingCompany.Psa, cert, refresh, default);

    [Fact]
    public async Task AnAnswerIsKept_UntilTheSettingsDaysAreUp()
    {
        Assert.False((await Verify()).FromCache);
        _clock.Advance(TimeSpan.FromDays(6.9));
        var kept = await Verify();
        Assert.True(kept.FromCache);
        Assert.Equal(("9", "PIKACHU"), (kept.Result!.Grade, kept.Result.CardName));
        Assert.Equal(1, _psa.Calls);

        _clock.Advance(TimeSpan.FromDays(0.2));
        Assert.False((await Verify()).FromCache);
        Assert.Equal(2, _psa.Calls);
        using var ctx = _store.Factory.CreateDbContext();
        Assert.Single(ctx.SlabCertCaches);
    }

    [Fact]
    public async Task Reverify_AsksAgain_ButTwiceInARowIsOneCall()
    {
        await Verify();
        _clock.Advance(TimeSpan.FromMinutes(1));
        _psa.Certs[Cert] = _psa.Certs[Cert] with { Grade = "10" };

        Assert.Equal("10", (await Verify(refresh: true)).Result!.Grade);
        Assert.True((await Verify(refresh: true)).FromCache);
        Assert.Equal(2, _psa.Calls);
    }

    [Fact]
    public async Task ACertificateNobodyKnows_IsRemembered_ForHalfADay()
    {
        Assert.Null((await Verify(cert: "99999999")).Result);
        Assert.True((await Verify(cert: "99999999")).FromCache);
        Assert.Equal(1, _psa.Calls);
        _clock.Advance(TimeSpan.FromHours(13));
        await Verify(cert: "99999999");
        Assert.Equal(2, _psa.Calls);
    }

    [Fact]
    public async Task TheSameCertificateAtOnce_IsAskedForOnce()
    {
        _psa.Gate = new TaskCompletionSource();
        var first = Verify();
        var second = Verify();
        await _psa.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _psa.Gate.SetResult();
        Assert.All(await Task.WhenAll(first, second), r => Assert.Equal("9", r.Result!.Grade));
        Assert.Equal(1, _psa.Calls);
    }

    [Fact]
    public async Task AFailure_IsNotKept_AndLeavesTheLastAnswer()
    {
        await Verify();
        _clock.Advance(TimeSpan.FromDays(8));
        _psa.Error = new SlabVerificationException(SlabVerificationError.RateLimited, "limit");
        Assert.Equal(SlabVerificationError.RateLimited, (await Assert.ThrowsAsync<SlabVerificationException>(() => Verify())).Error);
        Assert.Equal("9", _service.Cached(GradingCompany.Psa, Cert)!.Grade);
        _psa.Error = null;
        Assert.False((await Verify()).FromCache);
    }

    [Fact]
    public async Task Images_AreAskedForOnDemand_Once_AndSurviveAReverify()
    {
        _psa.Images = ["https://img.example/front.jpg"];
        await Verify();
        Assert.Equal(0, _psa.ImageCalls);

        Assert.Equal(_psa.Images, await _service.ImagesAsync(GradingCompany.Psa, Cert, default));
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Verify(refresh: true);
        Assert.Equal(_psa.Images, await _service.ImagesAsync(GradingCompany.Psa, Cert, default));
        Assert.Equal(1, _psa.ImageCalls);
    }

    [Fact]
    public async Task ACompanyWithoutAService_OrWithoutAToken_IsNotConfigured()
    {
        Assert.Equal(SlabVerificationError.NotConfigured,
            (await Assert.ThrowsAsync<SlabVerificationException>(() => _service.VerifyAsync(GradingCompany.Cgc, "1", false, default))).Error);
        _psa.IsConfigured = false;
        Assert.Equal(SlabVerificationError.NotConfigured, (await Assert.ThrowsAsync<SlabVerificationException>(() => Verify())).Error);
        Assert.Equal(0, _psa.Calls);
    }

    [Fact]
    public async Task Test_AsksEveryTime_AndKeepsNothing()
    {
        await _service.TestAsync(GradingCompany.Psa, default);
        await _service.TestAsync(GradingCompany.Psa, default);
        Assert.Equal(2, _psa.Calls);
        using var ctx = _store.Factory.CreateDbContext();
        Assert.Empty(ctx.SlabCertCaches);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(45, 45)]
    [InlineData(9999, 365)]
    public void Settings_KeepTheDaysInRange(int days, int expected)
    {
        _data.Settings.Save(new SlabSettings { CacheDays = days });
        Assert.Equal(expected, new SlabSettingsService(_data).Get().CacheDays);
    }
}

public sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>A grading company that answers from a list.</summary>
public sealed class FakeSlabProvider : ISlabVerificationProvider
{
    private int _calls;
    public Dictionary<string, SlabVerificationResult> Certs { get; } = [];
    public IReadOnlyList<string> Images { get; set; } = [];
    public Exception? Error { get; set; }
    public TaskCompletionSource? Gate { get; set; }
    public TaskCompletionSource Started { get; } = new();
    public int Calls => _calls;
    public int ImageCalls { get; private set; }
    public GradingCompany Company => GradingCompany.Psa;
    public bool IsConfigured { get; set; } = true;

    public async Task<SlabVerificationResult?> VerifyCertAsync(string certNumber, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        Started.TrySetResult();
        if (Gate is not null) await Gate.Task;
        return Error is not null ? throw Error : Certs.GetValueOrDefault(certNumber);
    }

    public Task<IReadOnlyList<string>> GetImageUrlsAsync(string certNumber, CancellationToken ct)
    {
        ImageCalls++;
        return Task.FromResult(Images);
    }
}

/// <summary>A throw-away data folder with the slab settings in it.</summary>
public sealed class SlabTestData : IDataPathService, IDisposable
{
    public SlabTestData()
    {
        Directory.CreateDirectory(DataDirectory);
        Settings = new SlabSettingsService(this);
    }

    public SlabSettingsService Settings { get; }
    public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), "omnicard-slabs-" + Guid.NewGuid().ToString("N"));
    public string ScansDirectory => DataDirectory;
    public string TempScansDirectory => DataDirectory;
    public string SymbolsCacheDirectory => DataDirectory;
    public string LogsDirectory => DataDirectory;
    public string TradesDirectory => DataDirectory;
    public string? PendingDataDirectory => null;
    public bool IsMigrationPending => false;
    public void SetPendingDataDirectory(string path) { }
    public void CommitMigration() { }
    public void CancelPendingMigration() { }
    public void Dispose() => Directory.Delete(DataDirectory, recursive: true);
}

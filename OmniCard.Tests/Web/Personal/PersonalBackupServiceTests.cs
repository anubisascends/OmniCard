using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Data;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Sales;
using OmniCard.Web.Data;
using OmniCard.Web.Services.Backup;

namespace OmniCard.Tests.Web.Personal;

public sealed class PersonalBackupServiceTests : IDisposable
{
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), $"omnicard-backup-{Guid.NewGuid():N}");
    private readonly Clock _clock = new(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
    private readonly StoreDb _storeDb;
    private readonly PersonalBackupService _backups;

    public PersonalBackupServiceTests()
    {
        _storeDb = new StoreDb(new AppEdition(Edition.Personal), new ConfigurationBuilder().Build(), _dataDir);
        _storeDb.PrepareFiles();
        using (var ctx = new OmniCardDbContext(_storeDb.StoreOptions()))
            ctx.Database.Migrate();
        using (var catalog = Scryfall())
            catalog.Database.EnsureCreated();
        _backups = new PersonalBackupService(_storeDb, _dataDir, _clock, NullLogger.Instance);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dataDir, recursive: true);
    }

    private ScryfallDbContext Scryfall()
    {
        var builder = new DbContextOptionsBuilder<ScryfallDbContext>();
        _storeDb.ConfigureCatalog<ScryfallDbContext>(builder);
        return new ScryfallDbContext(builder.Options);
    }

    private List<string> CustomerNames()
    {
        using var ctx = new OmniCardDbContext(_storeDb.StoreOptions());
        return ctx.Customers.OrderBy(c => c.Name).Select(c => c.Name).ToList();
    }

    private void AddCustomer(string name)
    {
        using var ctx = new OmniCardDbContext(_storeDb.StoreOptions());
        ctx.Customers.Add(new Customer { Name = name });
        ctx.SaveChanges();
    }

    [Fact]
    public void Restore_BringsBackTheStoreSettingsAndCorrections_AfterASafetyBackup()
    {
        AddCustomer("Alice");
        File.WriteAllText(Path.Combine(_dataDir, "sales-settings.json"), "{\"v\":1}");
        using (var catalog = Scryfall())
            HashCorrectionUpsert.Upsert(catalog, 123456789UL, "card-1", null, h => h.CardName = "Bolt");
        var backup = _backups.Create(BackupKind.Manual);

        // Things change after the backup...
        _clock.Advance(TimeSpan.FromMinutes(5));
        AddCustomer("Bob");
        File.WriteAllText(Path.Combine(_dataDir, "sales-settings.json"), "{\"v\":2}");
        using (var catalog = Scryfall())
        {
            catalog.HashCorrections.RemoveRange(catalog.HashCorrections);
            catalog.SaveChanges();
        }

        // ...and the backup is restored at the next start.
        Assert.True(_backups.RequestRestore(backup.Name));
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(backup.Name, _backups.RestoreIfRequested(zipArgument: null));
        Assert.Equal(1, _backups.ApplyRestoredCorrections());

        Assert.Equal(["Alice"], CustomerNames());
        Assert.Equal("{\"v\":1}", File.ReadAllText(Path.Combine(_dataDir, "sales-settings.json")));
        using (var catalog = Scryfall())
            Assert.Equal("Bolt", Assert.Single(catalog.HashCorrections).CardName);
        Assert.Contains(_backups.List(), b => b.Kind == BackupKind.Safety);
        Assert.Null(_backups.RestoreIfRequested(zipArgument: null)); // asked for once, done once
    }

    [Fact]
    public void Prune_KeepsTheNewestAutomaticBackups_AndEveryManualOne()
    {
        for (var i = 0; i < PersonalBackupService.AutomaticToKeep + 3; i++)
        {
            _backups.Create(BackupKind.Daily);
            _clock.Advance(TimeSpan.FromDays(1));
        }
        _backups.Create(BackupKind.Manual);

        _backups.Prune();

        Assert.Equal(PersonalBackupService.AutomaticToKeep, _backups.List().Count(b => b.Kind == BackupKind.Daily));
        Assert.Single(_backups.List(), b => b.Kind == BackupKind.Manual);
    }

    [Fact]
    public void TheDailyBackup_IsMadeOnceADay()
    {
        var daily = new PersonalBackupHostedService(_backups, _clock, NullLogger<PersonalBackupHostedService>.Instance);

        Assert.True(daily.RunIfDue());
        _clock.Advance(TimeSpan.FromHours(23));
        Assert.False(daily.RunIfDue());
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.True(daily.RunIfDue());
    }

    [Theory]
    [InlineData("../omnicard.db")]
    [InlineData("omnicard-20261209-120000-manual.zip/../../x")]
    [InlineData("sales-settings.json")]
    public void OnlyABackupsOwnName_IsResolved(string name)
    {
        _backups.Create(BackupKind.Manual);
        Assert.Null(_backups.PathOf(name));
        Assert.False(_backups.Delete(name));
        Assert.False(_backups.RequestRestore(name));
    }

    [Fact]
    public void ABackupFromANewerFormat_IsNotRestored()
    {
        var zip = Path.Combine(_dataDir, "future.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open()))
            writer.Write("{\"format\":99,\"appVersion\":\"9.9\",\"createdUtc\":\"2030-01-01T00:00:00Z\",\"kind\":\"Manual\"}");
        AddCustomer("Alice");

        Assert.Throws<InvalidDataException>(() => _backups.RestoreIfRequested(zip));
        Assert.Equal(["Alice"], CustomerNames());
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}

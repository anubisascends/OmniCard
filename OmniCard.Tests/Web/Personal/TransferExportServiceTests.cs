using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Data;
using OmniCard.Data.Transfer;
using OmniCard.Web.Services.Transfer;

namespace OmniCard.Tests.Web.Personal;

public sealed class TransferExportServiceTests : IDisposable
{
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), $"omnicard-export-{Guid.NewGuid():N}");
    private readonly Clock _clock = new(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
    private readonly TransferExportService _exports;

    public TransferExportServiceTests()
    {
        var builder = new DbContextOptionsBuilder<OmniCardDbContext>();
        SqliteStore.Configure(builder, SqliteStore.ConnectionString(SqliteStore.StorePath(_dataDir)));
        Directory.CreateDirectory(Path.Combine(_dataDir, SqliteStore.FolderName));
        using (var ctx = new OmniCardDbContext(builder.Options))
            ctx.Database.Migrate();
        _exports = new TransferExportService(_dataDir, _clock, NullLogger<TransferExportService>.Instance);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dataDir, recursive: true);
    }

    [Fact]
    public async Task Start_WritesATransferFile_AndKeepsTheNewestThree()
    {
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("Running", _exports.Start().State);
            await _exports.WaitAsync();
            Assert.Equal("Done", _exports.Status().State);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        var files = _exports.Status().Files;
        Assert.Equal(TransferExportService.Keep, files.Count);
        Assert.Equal("OmniCard-transfer-20261209-120300.omnicard", files[0].Name);
        using var package = TransferPackageReader.Open(_exports.PathOf(files[0].Name)!);
        Assert.Equal(TransferPackage.FormatVersion, package.Manifest.Format);
    }

    [Theory]
    [InlineData("../omnicard.db")]
    [InlineData("OmniCard-transfer-20261209-120000.zip")]
    public void PathOf_ResolvesOnlyTransferFileNames(string name) => Assert.Null(_exports.PathOf(name));

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}

using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Data.Catalogs;
using OmniCard.Data.Transfer;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Views;

namespace OmniCard.Tests.Data.Transfer;

/// <summary>
/// OmniCard Personal → OmniCard Server: a Personal data folder is written into a transfer file and imported
/// into a fresh store (SQLite standing in for SQL Server: the copier is the same apart from IDENTITY_INSERT,
/// which is checked live).
/// </summary>
public sealed class TransferImporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"omnicard-transfer-{Guid.NewGuid():N}");
    private string Personal => Path.Combine(_root, "personal");
    private string Server => Path.Combine(_root, "server");
    private string Package => Path.Combine(_root, "move.omnicard");

    private const int ServerAdmin = 1;
    private const int Importer = 2;

    public TransferImporterTests()
    {
        Directory.CreateDirectory(Personal);
        Directory.CreateDirectory(Server);
        using (var personal = Store(Personal))
        {
            personal.Database.Migrate();
            personal.Users.Add(new User { Id = 1, Username = "Admin", IsSystem = true, IsAdmin = true });
            personal.Roles.Add(new Role { Name = "Administrator", IsSystem = true });
            personal.DeckTypes.Add(new DeckType { Id = 1, Game = CardGame.Mtg, Name = "Commander", IsBuiltIn = true, BuiltInKey = "mtg-commander" });
            personal.SaveChanges();
        }
        using (var server = Store(Server))
        {
            server.Database.Migrate();
            server.Users.AddRange(
                new User { Id = ServerAdmin, Username = "Admin", IsSystem = true, IsAdmin = true },
                new User { Id = Importer, Username = "andrew", IsAdmin = true });
            server.Roles.Add(new Role { Name = "Administrator", IsSystem = true });
            server.DeckTypes.Add(new DeckType { Id = 1, Game = CardGame.Mtg, Name = "Commander", IsBuiltIn = true, BuiltInKey = "mtg-commander" });
            server.MigrationState.Add(new MigrationState { Key = "ServerOnlyMarker", CompletedAt = DateTime.UtcNow });
            server.UserPreferences.AddRange(
                new UserPreference { UserId = Importer, Key = "scan.review", Value = "{\"server\":true}" },
                new UserPreference { UserId = Importer, Key = "theme", Value = "\"dark\"" });
            server.SaveChanges();
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static OmniCardDbContext Store(string dataDir)
    {
        var builder = new DbContextOptionsBuilder<OmniCardDbContext>();
        SqliteStore.Configure(builder, SqliteStore.ConnectionString(SqliteStore.StorePath(dataDir)));
        Directory.CreateDirectory(Path.GetDirectoryName(SqliteStore.StorePath(dataDir))!);
        return new OmniCardDbContext(builder.Options);
    }

    private static DbContextOptions<OmniCardDbContext> StoreOptions(string dataDir)
    {
        var builder = new DbContextOptionsBuilder<OmniCardDbContext>();
        SqliteStore.Configure(builder, SqliteStore.ConnectionString(SqliteStore.StorePath(dataDir)));
        return builder.Options;
    }

    private static ScryfallDbContext Scryfall(string dataDir)
    {
        var builder = new DbContextOptionsBuilder<ScryfallDbContext>();
        SqliteStore.ConfigureCatalog(builder, SqliteStore.ConnectionString(SqliteStore.CatalogPath(dataDir, "Scryfall")));
        return new ScryfallDbContext(builder.Options);
    }

    private TransferImportOptions Options(int user = Importer) => new()
    {
        PackagePath = Package,
        DataDirectory = Server,
        WorkDirectory = Path.Combine(_root, "work"),
        TargetStore = StoreOptions(Server),
        ConfigureCatalog = (builder, catalog) =>
            SqliteStore.ConfigureCatalog(builder, SqliteStore.ConnectionString(SqliteStore.CatalogPath(Server, catalog.Suffix))),
        ImportingUserId = user,
    };

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>A Personal collection with a bit of everything; returns the lot's id.</summary>
    private int FillPersonal()
    {
        int lotId;
        using (var personal = Store(Personal))
        {
            // Ids with gaps, so keeping them is visible.
            personal.DeckTypes.Add(new DeckType { Id = 40, Game = CardGame.Mtg, Name = "Pauper cube" });
            var box = new StorageContainer { Id = 17, Name = "Red box", SiteId = Site.DefaultSiteId, ContainerType = ContainerType.Box };
            var product = new Product { Id = 23, Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Lightning Bolt", GameCardId = "bolt" };
            personal.StorageContainers.Add(box);
            personal.Products.Add(product);
            personal.SaveChanges();
            var lot = new InventoryLot
            {
                Id = 31, ProductId = 23, Quantity = 4, LocationId = 17, UnitCost = 1.25m,
                ScanImagePath = "scans/bolt.jpg",
                TradePhotoPath = Path.Combine(Personal, "trades", "7", "photo.jpg"),
            };
            personal.Lots.Add(lot);
            var customer = new Customer { Id = 5, Name = "Alice" };
            personal.Customers.Add(customer);
            personal.SaveChanges();
            personal.Orders.Add(new Order { Id = 9, CustomerId = 5 });
            personal.UserPreferences.AddRange(
                new UserPreference { UserId = 1, Key = "scan.review", Value = "{\"personal\":true}" },
                new UserPreference { UserId = 1, Key = "personal.welcome", Value = "\"done\"" });
            personal.SavedViews.Add(new SavedView { UserId = 1, Page = SavedViewPage.Collection, Name = "Mine" });
            personal.SavedViews.Add(new SavedView { UserId = null, Page = SavedViewPage.Collection, Name = "Shared" });
            personal.SaveChanges();
            lotId = lot.Id;
        }
        using (var catalog = Scryfall(Personal))
        {
            catalog.Database.EnsureCreated();
            HashCorrectionUpsert.Upsert(catalog, 987654321UL, "bolt", 12UL, h => h.CardName = "Lightning Bolt");
        }

        WriteFile(Path.Combine(Personal, "scans", "bolt.jpg"), "scan");
        WriteFile(Path.Combine(Personal, "trades", "7", "photo.jpg"), "photo");
        WriteFile(Path.Combine(Personal, "branding", "logo.png"), "logo");
        WriteFile(Path.Combine(Personal, "card-images", "Mtg", "bolt.jpg"), "art"); // re-downloaded, not carried
        WriteFile(Path.Combine(Personal, "sales-settings.json"), "{\"from\":\"personal\"}");
        WriteFile(Path.Combine(Personal, "scanner-settings.json"), "{\"from\":\"personal\"}");
        WriteFile(Path.Combine(Personal, "scan-folder-settings.json"), "{\"path\":\"C:\\\\Scans\"}");
        WriteFile(Path.Combine(Personal, "appsettings.json"), "{\"Edition\":\"Personal\"}");
        return lotId;
    }

    private TransferManifest WritePackage() =>
        TransferPackageWriter.Write(Personal, Package, "9.9.9-test");

    [Fact]
    public void Import_CarriesTheCollectionKeepingIds_AndHandsTheOwnersThingsToTheImporter()
    {
        var lotId = FillPersonal();
        WriteFile(Path.Combine(Server, "scanner-settings.json"), "{\"from\":\"server\"}");
        var manifest = WritePackage();
        Assert.Equal(1, manifest.Corrections["Scryfall"]);
        Assert.DoesNotContain(manifest.Entries, e => e.Name.Contains("card-images") || e.Name.Contains("appsettings")
                                                     || e.Name.Contains("scan-folder-settings"));

        var report = TransferImporter.Import(Options());

        using var server = Store(Server);
        var lot = server.Lots.Single();
        Assert.Equal(lotId, lot.Id);
        Assert.Equal(17, lot.LocationId);
        Assert.Equal(23, lot.ProductId);
        Assert.Equal(1.25m, lot.UnitCost);
        Assert.Equal("scans/bolt.jpg", lot.ScanImagePath);
        Assert.Equal(Path.Combine(Server, "trades", "7", "photo.jpg"), lot.TradePhotoPath);
        Assert.Equal("Red box", server.StorageContainers.Single().Name);
        Assert.Equal(9, server.Orders.Single().Id);
        Assert.Equal(5, server.Orders.Single().CustomerId);
        Assert.Equal([1, 40], server.DeckTypes.OrderBy(d => d.Id).Select(d => d.Id).ToList());
        Assert.Equal(Site.DefaultSiteId, server.Sites.Single().Id);
        // The server's repair markers give way to the file's (none).
        Assert.Empty(server.MigrationState);

        // Users and roles stay the server's; the owner's things become the importer's.
        Assert.Equal(["Admin", "andrew"], server.Users.OrderBy(u => u.Id).Select(u => u.Username).ToList());
        Assert.Single(server.Roles);
        var prefs = server.UserPreferences.OrderBy(p => p.Key).ToList();
        Assert.All(prefs, p => Assert.Equal(Importer, p.UserId));
        Assert.Equal(["personal.welcome", "scan.review", "theme"], prefs.Select(p => p.Key).ToList());
        Assert.Equal("{\"personal\":true}", prefs.Single(p => p.Key == "scan.review").Value);
        Assert.Equal(Importer, server.SavedViews.Single(v => v.Name == "Mine").UserId);
        Assert.Null(server.SavedViews.Single(v => v.Name == "Shared").UserId);

        // Pictures, settings and corrections.
        Assert.Equal("scan", File.ReadAllText(Path.Combine(Server, "scans", "bolt.jpg")));
        Assert.Equal("photo", File.ReadAllText(Path.Combine(Server, "trades", "7", "photo.jpg")));
        Assert.Equal("logo", File.ReadAllText(Path.Combine(Server, "branding", "logo.png")));
        Assert.False(Directory.Exists(Path.Combine(Server, "card-images")));
        Assert.Equal(3, report.FilesCopied);
        Assert.Equal("{\"from\":\"personal\"}", File.ReadAllText(Path.Combine(Server, "sales-settings.json")));
        Assert.Equal("{\"from\":\"server\"}", File.ReadAllText(Path.Combine(Server, "scanner-settings.json")));
        Assert.False(File.Exists(Path.Combine(Server, "scan-folder-settings.json")));
        Assert.False(File.Exists(Path.Combine(Server, "appsettings.json")));
        Assert.Equal(["sales-settings.json"], report.SettingsWritten);
        Assert.Equal(["scanner-settings.json"], report.SettingsKept);
        using (var catalog = Scryfall(Server))
        {
            var correction = catalog.HashCorrections.Single();
            Assert.Equal(987654321UL, correction.ScanHash);
            Assert.Equal("bolt", correction.CorrectCardId);
            Assert.Equal("Lightning Bolt", correction.CardName);
        }
        Assert.Equal(1, report.Corrections["Mtg"]);
        Assert.Equal(["Mtg"], report.Games);

        // Every table copied what the file said it had.
        Assert.All(report.Tables.Where(t => !t.Skipped), t => Assert.Equal(t.Expected, t.Copied));
        Assert.Contains(report.Tables, t => t.Table == "Users" && t.Skipped);

        // New rows on the server carry on after the imported ids.
        server.Lots.Add(new InventoryLot { ProductId = 23, Quantity = 1 });
        server.SaveChanges();
        Assert.True(server.Lots.Max(l => l.Id) > lotId);
    }

    [Fact]
    public void Import_RefusesAServerThatAlreadyHasACollection_AndChangesNothing()
    {
        FillPersonal();
        WritePackage();
        using (var server = Store(Server))
        {
            server.Customers.Add(new Customer { Name = "Existing" });
            server.SaveChanges();
        }

        var ex = Assert.Throws<TransferException>(() => TransferImporter.Import(Options()));
        Assert.Contains("Customers (1)", ex.Message);

        using var after = Store(Server);
        Assert.Empty(after.Lots);
        Assert.Equal("Existing", after.Customers.Single().Name);
        Assert.False(Directory.Exists(Path.Combine(Server, "scans")));
    }

    [Fact]
    public void FindBlockingData_IgnoresWhatAFreshServerHas()
    {
        using var server = Store(Server);
        Assert.Empty(TransferImporter.FindBlockingData(server));

        server.DeckTypes.Add(new DeckType { Game = CardGame.Mtg, Name = "House rules" });
        server.Sites.Add(new Site { Name = "Shop" });
        server.SaveChanges();
        Assert.Equal(["DeckTypes (1)", "Sites (1)"], TransferImporter.FindBlockingData(server).Order().ToList());
    }

    [Fact]
    public void Import_RefusesAFileFromANewerOmniCard()
    {
        FillPersonal();
        using (var personal = Store(Personal))
            personal.Database.ExecuteSqlRaw(
                "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('99991231000000_FromTheFuture', '99.0')");
        WritePackage();

        var ex = Assert.Throws<TransferException>(() => TransferImporter.Import(Options()));
        Assert.Contains("newer OmniCard (9.9.9-test)", ex.Message);
        using var server = Store(Server);
        Assert.Empty(server.Lots);
    }

    [Fact]
    public void Open_RefusesANewerFormat()
    {
        FillPersonal();
        WritePackage();
        RewriteEntry(TransferPackage.ManifestEntry, bytes =>
        {
            var json = System.Text.Encoding.UTF8.GetString(bytes).Replace("\"format\": 1", "\"format\": 99");
            return System.Text.Encoding.UTF8.GetBytes(json);
        });

        var ex = Assert.Throws<TransferException>(() => TransferPackageReader.Open(Package));
        Assert.Contains("newer OmniCard", ex.Message);
    }

    [Fact]
    public void Import_RefusesADamagedFile_BeforeCopyingTheDatabase()
    {
        FillPersonal();
        WritePackage();
        RewriteEntry("files/scans/bolt.jpg", _ => "SCAN"u8.ToArray()); // same size, different bytes

        var ex = Assert.Throws<TransferException>(() => TransferImporter.Import(Options()));
        Assert.Contains("damaged", ex.Message);
        using var server = Store(Server);
        Assert.Empty(server.Lots);
    }

    [Fact]
    public void Open_RefusesSomethingThatIsntATransferFile()
    {
        File.WriteAllText(Package, "not a zip");
        Assert.Throws<TransferException>(() => TransferPackageReader.Open(Package));
    }

    [Theory]
    [InlineData("files/../evil.txt")]
    [InlineData("files/scans/../../evil.txt")]
    [InlineData("files/db/omnicard.db")]
    [InlineData("files/evil.txt")]
    [InlineData("files/scans/C:\\evil.txt")]
    public void TargetPath_RefusesNamesOutsideTheCarriedFolders(string name) =>
        Assert.Throws<TransferException>(() => TransferPackageReader.TargetPath(name, Server));

    [Fact]
    public void TargetPath_PutsAPictureInItsFolder() =>
        Assert.Equal(Path.Combine(Server, "scan-batches", "4", "a.jpg"),
            TransferPackageReader.TargetPath("files/scan-batches/4/a.jpg", Server));

    [Theory]
    [InlineData(@"C:\Users\me\AppData\Local\OmniCard Personal\trades\7\a.jpg", @"C:\Users\me\AppData\Local\OmniCard Personal", true)]
    [InlineData(@"c:/users/me/appdata/local/omnicard personal/trades/7/a.jpg", @"C:\Users\me\AppData\Local\OmniCard Personal\", true)]
    [InlineData(@"D:\elsewhere\a.jpg", @"C:\Users\me\AppData\Local\OmniCard Personal", false)]
    [InlineData("scans/a.jpg", @"C:\Users\me\AppData\Local\OmniCard Personal", false)]
    public void MovePath_MovesOnlyPathsUnderTheSourceFolder(string path, string source, bool moved)
    {
        var target = Path.Combine(Path.GetTempPath(), "server-data");
        var result = TransferColumns.MovePath(path, source, target);
        if (moved)
            Assert.Equal(Path.Combine(target, "trades", "7", "a.jpg"), result);
        else
            Assert.Equal(path, result);
    }

    [Fact]
    public void EveryUserIdColumnOfTheStoreIsRepointed()
    {
        using var store = Store(Personal);
        var notRepointed = new[] { typeof(User), typeof(Role), typeof(SiteAccessGrant) };
        var userColumns = store.Model.GetEntityTypes()
            .Where(e => !notRepointed.Contains(e.ClrType))
            .SelectMany(e => e.GetProperties()
                .Where(p => p.Name.EndsWith("UserId", StringComparison.Ordinal) && !p.IsShadowProperty())
                .Select(p => (e.ClrType, p.Name)))
            .ToHashSet();
        var listed = TransferColumns.UserIds.Select(c => (c.Entity, c.Property)).ToHashSet();
        Assert.Equal(userColumns.OrderBy(c => c.ToString()), listed.OrderBy(c => c.ToString()));
    }

    [Fact]
    public void TheStoreHasNothingANoTrackingCopyWouldLose()
    {
        using var store = Store(Personal);
        Assert.Empty(StoreCopier.UncopyableProperties(store));
    }

    private void RewriteEntry(string name, Func<byte[], byte[]> change)
    {
        using var zip = ZipFile.Open(Package, ZipArchiveMode.Update);
        var entry = zip.GetEntry(name)!;
        byte[] bytes;
        using (var stream = entry.Open())
        using (var buffer = new MemoryStream())
        {
            stream.CopyTo(buffer);
            bytes = buffer.ToArray();
        }
        entry.Delete();
        using var replaced = zip.CreateEntry(name).Open();
        replaced.Write(change(bytes));
    }
}

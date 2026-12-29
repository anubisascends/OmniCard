using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Fakes;
using OmniCard.Data;
using OmniCard.Collection;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Binder;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.ImportExport;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Storage;
using OmniCard.Collection.ImportExport;

namespace OmniCard.Tests.Services.ImportExport;

public class CsvImportTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<OmniCardDbContext> _dbFactory;

    public CsvImportTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "OmniCardTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);

        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<OmniCardDbContext>()
            .UseSqlite(_connection)
            .Options;
        _dbFactory = new TestOmniDbFactory(options);
        using var ctx = _dbFactory.CreateDbContext();
        ctx.Database.EnsureCreated();

        // Seed Bulk container for imports
        ctx.StorageContainers.Add(new StorageContainer
        {
            Name = "Bulk",
            ContainerType = ContainerType.Bulk,
            IsSystem = true,
            SortOrder = 0,
        });
        ctx.SaveChanges();
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private CsvExportImportService CreateService(IStorageContainerService? containerService = null)
    {
        return new CsvExportImportService(
            CreateCardService(),
            containerService ?? new StubContainerService(),
            NullLogger<CsvExportImportService>.Instance);
    }

    private CardService CreateCardService() => new(
        new StubHashService(),
        [],
        _dbFactory,
        new StubOcrService(),
        NullLogger<CardService>.Instance,
        new DataPathService(Path.GetTempPath()),
        new NullScanDiagnosticService(),
        new NullAuditService(),
        new StubScannerSettingsService());

    private string WriteCsv(string filename, string content)
    {
        var path = Path.Combine(_tempDir, filename);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void PreviewImport_DetectsAppNativeFormat()
    {
        var path = WriteCsv("native.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,abc-123,Lightning Bolt,Alpha,LEA,161,common,NM,False,5.99,2026-01-15T00:00:00.0000000Z,,,,\n");

        var preview = CreateService().PreviewImport(path);
        Assert.Equal(CsvFormat.AppNative, preview.DetectedFormat);
        Assert.Single(preview.Cards);
        Assert.Equal("Lightning Bolt", preview.Cards[0].Name);
        Assert.Equal(CardGame.Mtg, preview.Cards[0].Game);
    }

    [Fact]
    public void AppNative_SlabsRoundTrip()
    {
        var path = Path.Combine(_tempDir, "slabs.csv");
        var slab = new CollectionCard
        {
            Game = CardGame.Mtg, GameCardId = "abc", Name = "Black Lotus", SetCode = "LEA", Condition = "NM", Quantity = 1,
            GradingCompany = GradingCompany.Bgs, CertNumber = "0001234567", Grade = "9.5", GradeValue = 9.5,
        };
        var raw = new CollectionCard { Game = CardGame.Mtg, GameCardId = "abc", Name = "Black Lotus", SetCode = "LEA", Condition = "NM", Quantity = 1 };
        CreateService().ExportAppNative(path, [slab, raw]);

        var cards = CreateService().PreviewImport(path).Cards;
        Assert.Equal((GradingCompany.Bgs, "0001234567", "9.5", 9.5), (cards[0].GradingCompany, cards[0].CertNumber, cards[0].Grade, cards[0].GradeValue));
        Assert.False(cards[1].IsSlab());
    }

    [Fact]
    public void PreviewImport_DetectsTcgPlayerFormat()
    {
        var path = WriteCsv("tcg.csv",
            "Quantity,Name,Set Name,Number,Condition,Printing,Price\n" +
            "1,Lightning Bolt,Alpha,161,Near Mint,Normal,5.99\n");

        var preview = CreateService().PreviewImport(path);
        Assert.Equal(CsvFormat.TcgPlayer, preview.DetectedFormat);
    }

    [Fact]
    public void PreviewImport_DetectsMoxfieldFormat()
    {
        var path = WriteCsv("mox.csv",
            "Count,Name,Edition,Collector Number,Condition,Foil,Purchase Price\n" +
            "1,Lightning Bolt,LEA,161,NM,,5.99\n");

        var preview = CreateService().PreviewImport(path);
        Assert.Equal(CsvFormat.Moxfield, preview.DetectedFormat);
    }

    [Theory]
    [InlineData("ja", "ja")]
    [InlineData("en", "en")]
    [InlineData("", "en")]
    public void PreviewImport_Manabox_ReadsLanguage(string language, string expected)
    {
        var csv = "Name,Set code,Set name,Collector number,Foil,Rarity,Quantity,Scryfall ID,Purchase price,Misprint,Altered,Condition,Language,Purchase price currency,Added\n"
                + $"Lightning Bolt,lea,Alpha,1,normal,common,1,abc-123,5.99,false,false,near_mint,{language},USD,2026-01-01T00:00:00.0000000Z\n";
        var preview = CreateService().PreviewImport(WriteCsv("manabox-lang.csv", csv));

        Assert.Equal(expected, Assert.Single(preview.Cards).Language);
    }

    [Fact]
    public void PreviewImport_Moxfield_ReadsLanguageName()
    {
        var path = WriteCsv("mox-lang.csv",
            "Count,Name,Edition,Collector Number,Condition,Language,Foil,Purchase Price\n" +
            "1,Lightning Bolt,LEA,161,NM,Japanese,,5.99\n");

        Assert.Equal("ja", Assert.Single(CreateService().PreviewImport(path).Cards).Language);
    }

    [Fact]
    public void PreviewImport_AppNative_WithoutLanguageColumn_DefaultsToEnglish()
    {
        var path = WriteCsv("native-old.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,abc-123,Lightning Bolt,Alpha,LEA,161,common,NM,False,5.99,2026-01-15T00:00:00.0000000Z,,,,\n");

        Assert.Equal("en", Assert.Single(CreateService().PreviewImport(path).Cards).Language);
    }

    [Fact]
    public void ExportAppNative_RoundTripsLanguage()
    {
        var path = Path.Combine(_tempDir, "roundtrip.csv");
        var svc = CreateService();
        svc.ExportAppNative(path, [new CollectionCard
        {
            Game = CardGame.OnePiece, GameCardId = "OP01-001@ja", Name = "Zoro", SetCode = "OP01", Number = "OP01-001",
            Condition = "NM", Language = "ja", Quantity = 1,
        }]);

        var card = Assert.Single(svc.PreviewImport(path).Cards);
        Assert.Equal("ja", card.Language);
        Assert.Equal("OP01-001@ja", card.GameCardId);
    }

    [Fact]
    public void PreviewImport_UnknownLanguage_ReadsEnglishAndWarns()
    {
        var csv = "Name,Set code,Set name,Collector number,Foil,Rarity,Quantity,Scryfall ID,Purchase price,Misprint,Altered,Condition,Language,Purchase price currency,Added\n"
                + "Lightning Bolt,lea,Alpha,1,normal,common,1,abc-123,5.99,false,false,near_mint,elvish,USD,2026-01-01T00:00:00.0000000Z\n";
        var preview = CreateService().PreviewImport(WriteCsv("manabox-bad-lang.csv", csv));

        Assert.Equal("en", Assert.Single(preview.Cards).Language);
        Assert.Contains(preview.Issues, i => i.Message.Contains("elvish"));
    }

    [Fact]
    public void PreviewImport_DetectsManaboxFormat()
    {
        var csv = "Name,Set code,Set name,Collector number,Foil,Rarity,Quantity,Scryfall ID,Purchase price,Misprint,Altered,Condition,Language,Purchase price currency,Added\n"
                + "Lightning Bolt,lea,Alpha,1,normal,common,1,abc-123,5.99,false,false,near_mint,en,USD,2026-01-01T00:00:00.0000000Z\n";
        var path = WriteCsv("manabox.csv", csv);
        var svc = CreateService();

        var preview = svc.PreviewImport(path);

        Assert.Equal(CsvFormat.Manabox, preview.DetectedFormat);
        Assert.Single(preview.Cards);
        Assert.Equal("abc-123", preview.Cards[0].GameCardId);
        Assert.Equal("NM", preview.Cards[0].Condition);
    }

    [Fact]
    public void PreviewImport_AppNative_ParsesLocationData()
    {
        var path = WriteCsv("loc.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,abc-123,Lightning Bolt,Alpha,LEA,161,common,NM,False,,2026-01-15T00:00:00.0000000Z,Red Binder,Binder,3,7,\n");

        var preview = CreateService().PreviewImport(path);
        Assert.Equal("Red Binder", preview.Cards[0].Container?.Name);
        Assert.Equal(3, preview.Cards[0].Page);
        Assert.Equal(7, preview.Cards[0].Slot);
    }

    [Fact]
    public void ImportCards_AddsCardsToDatabase()
    {
        var path = WriteCsv("import.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,abc-123,Lightning Bolt,Alpha,LEA,161,common,NM,False,5.99,2026-01-15T00:00:00.0000000Z,,,,\n");

        var svc = CreateService();
        var preview = svc.PreviewImport(path);
        var count = svc.ImportCards(preview, skipDuplicates: false);

        Assert.Equal(1, count);

        using var ctx = _dbFactory.CreateDbContext();
        var lot = ctx.Lots.AsNoTracking().Include(l => l.Product).First();
        Assert.Equal("Lightning Bolt", lot.Product.Name);
        Assert.Equal("abc-123", lot.Product.GameCardId);
        Assert.Equal(5.99m, lot.UnitCost);
    }

    [Fact]
    public void ImportCards_SkipsDuplicates()
    {
        // Seed a card (Product + Lot)
        using (var ctx = _dbFactory.CreateDbContext())
        {
            SeedExisting(ctx);
        }

        var path = WriteCsv("dup.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,abc-123,Lightning Bolt,Alpha,LEA,161,common,NM,False,,,,,,,\n");

        var svc = CreateService();
        var preview = svc.PreviewImport(path);
        var count = svc.ImportCards(preview, skipDuplicates: true);

        Assert.Equal(0, count);
    }

    [Fact]
    public void ImportCards_AddsDuplicatesWhenNotSkipping()
    {
        // Seed a card (Product + Lot)
        using (var ctx = _dbFactory.CreateDbContext())
        {
            SeedExisting(ctx);
        }

        var path = WriteCsv("dup2.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,abc-123,Lightning Bolt,Alpha,LEA,161,common,NM,False,,,,,,,\n");

        var svc = CreateService();
        var preview = svc.PreviewImport(path);
        var count = svc.ImportCards(preview, skipDuplicates: false);

        Assert.Equal(1, count);

        using var ctx2 = _dbFactory.CreateDbContext();
        Assert.Equal(2, ctx2.Lots.Count());
    }

    [Fact]
    public void ImportCards_NativeFoilTypeColumn_IsPreserved()
    {
        var path = WriteCsv("finish.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,FoilType,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,abc-123,Lightning Bolt,Alpha,LEA,161,common,NM,True,Etched,,,,,,,\n");

        var svc = CreateService();
        var preview = svc.PreviewImport(path);
        svc.ImportCards(preview, skipDuplicates: false);

        using var ctx = _dbFactory.CreateDbContext();
        var product = ctx.Products.AsNoTracking().Single(p => p.GameCardId == "abc-123");
        Assert.True(product.Foil);
        Assert.Equal("Etched", product.FoilType);
    }

    [Fact]
    public void ImportCards_DefaultFoilTreatment_AppliesToFoilRowsWithoutFinish()
    {
        // No FoilType column at all; the foil row must pick up the dialog's default treatment,
        // while the non-foil row stays null.
        var path = WriteCsv("default-finish.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,foil-1,Lightning Bolt,Alpha,LEA,161,common,NM,True,,,,,,,\n" +
            "Mtg,plain-1,Counterspell,Alpha,LEA,55,common,NM,False,,,,,,,\n");

        var svc = CreateService();
        var preview = svc.PreviewImport(path);
        svc.ImportCards(preview, skipDuplicates: false, targetContainerId: null, defaultFoilType: "Rainbow");

        using var ctx = _dbFactory.CreateDbContext();
        Assert.Equal("Rainbow", ctx.Products.AsNoTracking().Single(p => p.GameCardId == "foil-1").FoilType);
        Assert.Null(ctx.Products.AsNoTracking().Single(p => p.GameCardId == "plain-1").FoilType);
    }

    [Fact]
    public void ImportCards_FoilRowNoDefault_FallsBackToBasicFinish()
    {
        var path = WriteCsv("basic-finish.csv",
            "Game,GameCardId,Name,SetName,SetCode,Number,Rarity,Condition,IsFoil,PurchasePrice,DateAdded,ContainerName,ContainerType,Page,Slot,Section\n" +
            "Mtg,foil-2,Lightning Bolt,Alpha,LEA,161,common,NM,True,,,,,,,\n");

        var svc = CreateService();
        var preview = svc.PreviewImport(path);
        svc.ImportCards(preview, skipDuplicates: false);

        using var ctx = _dbFactory.CreateDbContext();
        Assert.Equal(FoilTypes.BasicFoilType(CardGame.Mtg),
            ctx.Products.AsNoTracking().Single(p => p.GameCardId == "foil-2").FoilType);
    }

    private static void SeedExisting(OmniCardDbContext ctx)
    {
        var product = new Product
        {
            Game = CardGame.Mtg,
            Category = ProductCategory.Single,
            GameCardId = "abc-123",
            Name = "Lightning Bolt",
            SetName = "Alpha",
            SetCode = "LEA",
            CollectorNumber = "161",
            Rarity = "common",
            Foil = false,
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        ctx.Lots.Add(new InventoryLot { ProductId = product.Id, Condition = "NM" });
        ctx.SaveChanges();
    }

    [Fact]
    public void PreviewImport_ManaboxFoil_MapsFoilCorrectly()
    {
        var csv = "Name,Set code,Set name,Collector number,Foil,Rarity,Quantity,Scryfall ID,Purchase price,Misprint,Altered,Condition,Language,Purchase price currency,Added\n"
                + "Lightning Bolt,lea,Alpha,1,foil,common,1,abc-123,,false,false,near_mint,en,USD,2026-01-01T00:00:00.0000000Z\n";
        var path = WriteCsv("foil.csv", csv);
        var svc = CreateService();

        var preview = svc.PreviewImport(path);

        Assert.True(preview.Cards[0].IsFoil);
    }

    [Fact]
    public void PreviewImport_TcgPlayer_MapsConditionCorrectly()
    {
        var path = WriteCsv("tcg_cond.csv",
            "Quantity,Name,Set Name,Number,Condition,Printing,Price\n" +
            "1,Lightning Bolt,Alpha,161,Lightly Played,Foil,3.50\n");

        var preview = CreateService().PreviewImport(path);
        Assert.Single(preview.Cards);
        Assert.Equal("LP", preview.Cards[0].Condition);
        Assert.True(preview.Cards[0].IsFoil);
        Assert.Equal(3.50m, preview.Cards[0].PurchasePrice);
    }

    private class TestOmniDbFactory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }

    private class StubHashService : IPerceptualHashService
    {
        public ulong ComputeHash(Stream imageStream, Action<HashStageResult>? onStage = null) => 0;
        public ulong ComputeEdgeHash(Stream imageStream, Action<HashStageResult>? onStage = null) => 0;
        public ulong[] ComputeArtHash(Stream imageStream, (double X, double Y, double W, double H)[] cropRegions, Action<HashStageResult>? onStage = null) => new ulong[cropRegions.Length];
    }

    private class StubOcrService : IOcrMatchingService
    {
        public Dictionary<string, ulong> SymbolHashes { get; set; } = [];
        public Task<OcrMatchResult> AnalyzeCardAsync(byte[] imageData) => Task.FromResult(new OcrMatchResult());
        public (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] imageData) => ([], 0);
        public Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] imageData) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] imageData) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] imageData, OcrCollectorSpec spec) => Task.FromResult<(string?, double)>((null, 0));
        public Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] imageData) => Task.FromResult<(string?, string?, double)>((null, null, 0));
    }

    private class NullScanDiagnosticService : IScanDiagnosticService
    {
        public void LogScanCompleted(string sessionId, ulong scanHash, CardMatch? match, MatchDiagnostics? diagnostics, ulong[]? artHashes, OcrMatchResult? ocrResult, FlagReason autoFlagReason) { }
        public void LogUserFlagged(ulong scanHash, ScannedCard card) { }
        public void LogUserConfirmed(ulong scanHash, ScannedCard card) { }
        public void LogUserCorrected(ulong scanHash, ScannedCard card, CardMatch newMatch) { }
        public void LogUserUnflagged(ulong scanHash, ScannedCard card, FlagReason previousReason) { }
        public void ExportDiagnostics(string filePath) { }
        public void ClearDiagnostics() { }
        public int GetEventCount() => 0;
    }

    private class NullAuditService : IAuditService
    {
        public bool IsAuditActive => false;
        public int? AuditLocationId => null;
        public string? AuditLocationName => null;
        public void StartAudit(int containerId) { }
        public void EndAudit() { }
        public CardMatch? FindScopedMatch(ulong hash, ulong[]? artHashes) => null;
        public AuditReport GenerateReport(IEnumerable<ScannedCard> scannedCards) => throw new NotImplementedException();
        public AuditReport GenerateFileAuditReport(int containerId, IEnumerable<CollectionCard> importedCards) => throw new NotImplementedException();
    }

    private class StubScannerSettingsService : IScannerSettingsService
    {
        public ScanWorkflowMode WorkflowMode { get; private set; } = ScanWorkflowMode.Store;
        public void SetWorkflowMode(ScanWorkflowMode mode) => WorkflowMode = mode;
    }

    private class StubContainerService : IStorageContainerService
    {
        private readonly List<StorageContainer> _containers =
        [
            new() { Id = 1, Name = "Bulk", ContainerType = ContainerType.Bulk, IsSystem = true, SortOrder = 0 }
        ];
        private int _nextId = 2;

        public List<StorageContainer> GetAll() => _containers;
        public StorageContainer GetBulk() => _containers.First(c => c.IsSystem);
        public bool NameExists(string name, CardGame? game, int? siteId, int? excludeId = null) =>
            _containers.Any(c => (excludeId == null || c.Id != excludeId) && c.Game == game
                && c.SiteId == (siteId ?? OmniCard.Shared.Sites.Site.DefaultSiteId)
                && string.Equals(c.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        public StorageContainer Create(string name, ContainerType type, int slotsPerPage = 9, CardGame? game = null, int? deckTypeId = null, int? siteId = null, IEnumerable<string>? defaultSets = null, int? locationTypeId = null)
        {
            var c = new StorageContainer
            {
                Id = _nextId++, Name = name, ContainerType = type, SlotsPerPage = slotsPerPage,
                Game = type == ContainerType.DeckBox ? game : null,
                DeckTypeId = type == ContainerType.DeckBox ? deckTypeId : null,
            };
            _containers.Add(c);
            return c;
        }
        public void SetDeckBox(int containerId, CardGame game, int? deckTypeId) { }
        public void SetCardFilter(int containerId, CardGame? game, IEnumerable<string>? defaultSets) { }
        public List<DeckBoxNeedsGame> GetDeckBoxesMissingGame() => [];
        public void Rename(int id, string newName) { }
        public void SetSite(int containerId, int siteId) { }
        public void Delete(int id, bool moveCardsToBulk = true) { }
        public int GetCardCount(int containerId) => 0;
        public void SetCoverCard(int containerId, int? cardId) { }
        public List<CollectionCard> GetCardsInContainer(int containerId) => [];
        public void SetExcludeFromDeckCheck(int containerId, bool exclude) { }
        public void SetAlwaysAvailable(int containerId, bool alwaysAvailable) { }
        public BinderLayout GetBinderLayout(int containerId) => throw new NotImplementedException();
        public void AddBinderSheet(int containerId, bool doubleSided) { }
        public BinderSheetInfo GetSheetForPage(int containerId, int page) => throw new NotImplementedException();
        public List<BinderSheetInfo> GetSheets(int containerId) => [];
        public void InsertBinderSheet(int containerId, int insertIndex, bool doubleSided) { }
        public void MoveBinderSheet(int containerId, int fromPage, int toIndex) { }
        public void ShiftPage(int containerId, int page, int deltaPages, BinderShiftScope scope) { }
        public void RemoveBinderSheet(int containerId, int page) { }
        public void SetSlotsPerPage(int containerId, int slotsPerPage) { }
        public void SetColumns(int containerId, int columns) { }
        public List<CollectionCard> GetPlacedCardsOnPage(int containerId, int page) => [];
        public void UnassignFromPage(int lotId) { }
        public void AssignCardToSlot(int lotId, int containerId, int page, int slot) { }
    }
}

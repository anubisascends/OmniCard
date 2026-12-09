using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class InitialSqlite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CardListItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CardListId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    GameCardId = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CardName = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SetCode = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    CollectorNumber = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    IsFoil = table.Column<bool>(type: "INTEGER", nullable: false),
                    FoilType = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    AddedMarketPrice = table.Column<double>(type: "REAL", nullable: true),
                    IsUnpriced = table.Column<bool>(type: "INTEGER", nullable: false),
                    SourceLotId = table.Column<int>(type: "INTEGER", nullable: true),
                    AwaitingPurchase = table.Column<bool>(type: "INTEGER", nullable: false),
                    SubstituteForCardId = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Source = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardListItems", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardLists",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Game = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Language = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    SourceUrl = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardLists", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Customers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Email = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Phone = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    TcgPlayerUsername = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    AddressLine1 = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    AddressLine2 = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    City = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    State = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    PostalCode = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Country = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Notes = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeckTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Game = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    IsBuiltIn = table.Column<bool>(type: "INTEGER", nullable: false),
                    BuiltInKey = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    DeckSizeMin = table.Column<int>(type: "INTEGER", nullable: true),
                    DeckSizeMax = table.Column<int>(type: "INTEGER", nullable: true),
                    MaxCopiesPerCard = table.Column<int>(type: "INTEGER", nullable: true),
                    Singleton = table.Column<bool>(type: "INTEGER", nullable: false),
                    BasicLandsExempt = table.Column<bool>(type: "INTEGER", nullable: false),
                    CopiesCountByCollectorNumber = table.Column<bool>(type: "INTEGER", nullable: false),
                    CommanderSlots = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeckTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "KioskSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CustomerName = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false, collation: "NOCASE"),
                    ActiveNameKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true, collation: "NOCASE"),
                    DeviceId = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastActivityAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClaimedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    ClaimedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskSessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LabelTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    PageWidthMm = table.Column<double>(type: "REAL", nullable: false),
                    PageHeightMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginTopMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginRightMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginBottomMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginLeftMm = table.Column<double>(type: "REAL", nullable: false),
                    Columns = table.Column<int>(type: "INTEGER", nullable: false),
                    Rows = table.Column<int>(type: "INTEGER", nullable: false),
                    ColumnGapMm = table.Column<double>(type: "REAL", nullable: false),
                    RowGapMm = table.Column<double>(type: "REAL", nullable: false),
                    Design = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabelTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Listings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LotId = table.Column<int>(type: "INTEGER", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    ListedPrice = table.Column<double>(type: "REAL", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    OriginalLocationId = table.Column<int>(type: "INTEGER", nullable: true),
                    ListedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PickedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ExternalRef = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    OrderLineId = table.Column<int>(type: "INTEGER", nullable: true),
                    Note = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Listings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MigrationState",
                columns: table => new
                {
                    Key = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MigrationState", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "MismatchLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ScanHash = table.Column<ulong>(type: "INTEGER", nullable: false),
                    ScanImagePath = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    OriginalCardId = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    OriginalName = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    OriginalSetCode = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    OriginalNumber = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    OriginalConfidence = table.Column<double>(type: "REAL", nullable: false),
                    CorrectedCardId = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CorrectedName = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CorrectedSetCode = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CorrectedNumber = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MismatchLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Movements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true),
                    Type = table.Column<string>(type: "TEXT", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitValue = table.Column<double>(type: "REAL", nullable: true),
                    Timestamp = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Note = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    RelatedMovementId = table.Column<int>(type: "INTEGER", nullable: true),
                    OrderLineId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Movements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OrderEdits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ChangesJson = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderEdits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OrderLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: true),
                    NameSnapshot = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SetSnapshot = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    ConditionSnapshot = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    IsFoilSnapshot = table.Column<bool>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitSalePrice = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderLines", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Products",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Game = table.Column<string>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SetCode = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Upc = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    GameCardId = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    CollectorNumber = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Rarity = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Foil = table.Column<bool>(type: "INTEGER", nullable: false),
                    FoilType = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    ImageUri = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    SetName = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Color = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    CardType = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    LastMarketPrice = table.Column<double>(type: "REAL", nullable: true),
                    PriceUpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Products", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    IsSystem = table.Column<bool>(type: "INTEGER", nullable: false),
                    Permissions = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScanBatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    FolderKey = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false, collation: "NOCASE"),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastFileUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    WaitingFiles = table.Column<int>(type: "INTEGER", nullable: false),
                    ReadyUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosedUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    IsFoil = table.Column<bool>(type: "INTEGER", nullable: false),
                    Condition = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true, collation: "NOCASE"),
                    Language = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true, collation: "NOCASE"),
                    SetCodes = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    DefaultContainerId = table.Column<int>(type: "INTEGER", nullable: true),
                    ScannerProfileId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    ClaimedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    ClaimedByName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    ClaimedUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanBatches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScanDiagnosticEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SessionId = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ScanHash = table.Column<ulong>(type: "INTEGER", nullable: false),
                    EventType = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Timestamp = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Payload = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanDiagnosticEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScanValidationRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    Query = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanValidationRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sites",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sites", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TagRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Query = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false, collation: "NOCASE"),
                    TagsJson = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TagRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tags",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tags", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Trades",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TradeSessionId = table.Column<int>(type: "INTEGER", nullable: true),
                    TradeRecordId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Game = table.Column<int>(type: "INTEGER", nullable: false),
                    CardName = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SetCode = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    SetName = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    CollectorNumber = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Foil = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsOffDatabase = table.Column<bool>(type: "INTEGER", nullable: false),
                    OffDbPhotoPath = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    EstimatedValue = table.Column<double>(type: "REAL", nullable: true),
                    Note = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    PhotoPath = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    OriginalLotId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ImportedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FirstFulfilledAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Trades", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TradeSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SessionRecordId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Note = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ReceivedPhotoPath = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    OutgoingValue = table.Column<double>(type: "REAL", nullable: false),
                    ReceivedValue = table.Column<double>(type: "REAL", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ImportedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FirstFulfilledAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TradeSessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Username = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Email = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    PasswordHash = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SetupKeyHash = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    SetupKeyIssuedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    SetupKeyFailedAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    IsSystem = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsAdmin = table.Column<bool>(type: "INTEGER", nullable: false),
                    RoleId = table.Column<int>(type: "INTEGER", nullable: true),
                    Overrides = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StoreCreditEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: false),
                    Amount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    IntakeId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreCreditEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreCreditEntries_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ScanBatchItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ScanBatchId = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    OriginalFileName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false, collation: "NOCASE"),
                    StoredFileName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false, collation: "NOCASE"),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    DuplicateOfItemId = table.Column<int>(type: "INTEGER", nullable: true),
                    ProcessedPath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true, collation: "NOCASE"),
                    PreviewFileName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: true, collation: "NOCASE"),
                    ScannerProfileId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    MatchJson = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    OverrideJson = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Error = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Include = table.Column<bool>(type: "INTEGER", nullable: false),
                    Verified = table.Column<bool>(type: "INTEGER", nullable: false),
                    Condition = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false, collation: "NOCASE"),
                    Language = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true, collation: "NOCASE"),
                    IsFoil = table.Column<bool>(type: "INTEGER", nullable: false),
                    FoilType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    PurchasePrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    TagsJson = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Note = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanBatchItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScanBatchItems_ScanBatches_ScanBatchId",
                        column: x => x.ScanBatchId,
                        principalTable: "ScanBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BuyListEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    MatchName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    GameCardId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false, collation: "NOCASE"),
                    SetCode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    SetName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    CollectorNumber = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    ImageUri = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    PinPrinting = table.Column<bool>(type: "INTEGER", nullable: false),
                    Foil = table.Column<bool>(type: "INTEGER", nullable: true),
                    WantedQuantity = table.Column<int>(type: "INTEGER", nullable: false),
                    AcquiredQuantity = table.Column<int>(type: "INTEGER", nullable: false),
                    Priority = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuyListEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BuyListEntries_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Intakes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: true),
                    CustomerName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    PriceBasis = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CashPercent = table.Column<double>(type: "REAL", precision: 9, scale: 2, nullable: false),
                    TradePercent = table.Column<double>(type: "REAL", precision: 9, scale: 2, nullable: false),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    LocationId = table.Column<int>(type: "INTEGER", nullable: false),
                    LocationName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    CardCount = table.Column<int>(type: "INTEGER", nullable: false),
                    MarketTotal = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CashPaid = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    TradePaid = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    SettingsJson = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Intakes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Intakes_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "KioskDevices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    LastSeenAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    SearchOtherSites = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskDevices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KioskDevices_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Orders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", nullable: false),
                    OrderNumber = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    OrderDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    StageKey = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    TrackingNumber = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Carrier = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    ShippingChargedToBuyer = table.Column<double>(type: "REAL", nullable: false),
                    ShippingCost = table.Column<double>(type: "REAL", nullable: false),
                    MarketplaceFees = table.Column<double>(type: "REAL", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ShippedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ImportedItemCount = table.Column<int>(type: "INTEGER", nullable: true),
                    ImportedProductValue = table.Column<double>(type: "REAL", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Orders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Orders_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SiteAccessGrants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false),
                    PrincipalType = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    PrincipalId = table.Column<int>(type: "INTEGER", nullable: false),
                    Level = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteAccessGrants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SiteAccessGrants_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StorageContainers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ContainerType = table.Column<string>(type: "TEXT", nullable: false),
                    IsSystem = table.Column<bool>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    CoverCardId = table.Column<int>(type: "INTEGER", nullable: true),
                    ExcludeFromDeckCheck = table.Column<bool>(type: "INTEGER", nullable: false),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    DefaultSets = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    DeckTypeId = table.Column<int>(type: "INTEGER", nullable: true),
                    SourceUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    SourceSyncedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AlwaysAvailable = table.Column<bool>(type: "INTEGER", nullable: false),
                    SlotsPerPage = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalPages = table.Column<int>(type: "INTEGER", nullable: false),
                    Columns = table.Column<int>(type: "INTEGER", nullable: false),
                    SheetSides = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StorageContainers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StorageContainers_DeckTypes_DeckTypeId",
                        column: x => x.DeckTypeId,
                        principalTable: "DeckTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_StorageContainers_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LotTags",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LotId = table.Column<int>(type: "INTEGER", nullable: false),
                    TagId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotTags", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LotTags_Tags_TagId",
                        column: x => x.TagId,
                        principalTable: "Tags",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DashboardLayouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: true),
                    LayoutJson = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DashboardLayouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DashboardLayouts_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SavedSearches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: true),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Context = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    GameKey = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    Query = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedSearches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SavedSearches_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserPreferences",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Key = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    Value = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false, collation: "NOCASE"),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserPreferences", x => new { x.UserId, x.Key });
                    table.ForeignKey(
                        name: "FK_UserPreferences_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IntakeLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    IntakeId = table.Column<int>(type: "INTEGER", nullable: false),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    GameCardId = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SetCode = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SetName = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CollectorNumber = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    IsFoil = table.Column<bool>(type: "INTEGER", nullable: false),
                    FoilType = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Condition = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Language = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    MarketPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    LowPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    BasePrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    IsManualPrice = table.Column<bool>(type: "INTEGER", nullable: false),
                    ConditionPercent = table.Column<double>(type: "REAL", precision: 9, scale: 2, nullable: false),
                    IsBulk = table.Column<bool>(type: "INTEGER", nullable: false),
                    Payout = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    UnitPaid = table.Column<double>(type: "REAL", precision: 18, scale: 4, nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true),
                    OnBuyList = table.Column<bool>(type: "INTEGER", nullable: false),
                    SetAsideLocationName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntakeLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IntakeLines_Intakes_IntakeId",
                        column: x => x.IntakeId,
                        principalTable: "Intakes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BinderDividers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ContainerId = table.Column<int>(type: "INTEGER", nullable: false),
                    Page = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false, collation: "NOCASE"),
                    Color = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BinderDividers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BinderDividers_StorageContainers_ContainerId",
                        column: x => x.ContainerId,
                        principalTable: "StorageContainers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeckBoxMissingCards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ContainerId = table.Column<int>(type: "INTEGER", nullable: false),
                    CardName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    SetCode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    CollectorNumber = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    MarkedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeckBoxMissingCards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeckBoxMissingCards_StorageContainers_ContainerId",
                        column: x => x.ContainerId,
                        principalTable: "StorageContainers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeckReturnReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DeckBoxId = table.Column<int>(type: "INTEGER", nullable: false),
                    DeckBoxName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    WholeDeck = table.Column<bool>(type: "INTEGER", nullable: false),
                    CardCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LinesJson = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeckReturnReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeckReturnReports_StorageContainers_DeckBoxId",
                        column: x => x.DeckBoxId,
                        principalTable: "StorageContainers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Lots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitCost = table.Column<double>(type: "REAL", nullable: true),
                    AcquisitionDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Source = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    LocationId = table.Column<int>(type: "INTEGER", nullable: true),
                    Condition = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Note = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Language = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true, collation: "NOCASE"),
                    ScanImagePath = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Page = table.Column<int>(type: "INTEGER", nullable: true),
                    Slot = table.Column<int>(type: "INTEGER", nullable: true),
                    Section = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    OriginLocationId = table.Column<int>(type: "INTEGER", nullable: true),
                    OriginPage = table.Column<int>(type: "INTEGER", nullable: true),
                    OriginSlot = table.Column<int>(type: "INTEGER", nullable: true),
                    OriginSection = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    IsMissing = table.Column<bool>(type: "INTEGER", nullable: false),
                    FlagReason = table.Column<string>(type: "TEXT", nullable: true),
                    IsTraded = table.Column<bool>(type: "INTEGER", nullable: false),
                    TradeNote = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    TradePhotoPath = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    FulfilledTradeId = table.Column<int>(type: "INTEGER", nullable: true),
                    FulfilledTradeSessionId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Lots_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Lots_StorageContainers_LocationId",
                        column: x => x.LocationId,
                        principalTable: "StorageContainers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "SavedViews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: true),
                    Page = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ContainerId = table.Column<int>(type: "INTEGER", nullable: true),
                    GameKey = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    StateJson = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedViews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SavedViews_StorageContainers_ContainerId",
                        column: x => x.ContainerId,
                        principalTable: "StorageContainers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SavedViews_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StorageLanes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ContainerId = table.Column<int>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false, collation: "NOCASE"),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    DefaultSets = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    RuleQuery = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StorageLanes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StorageLanes_StorageContainers_ContainerId",
                        column: x => x.ContainerId,
                        principalTable: "StorageContainers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EbayListings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LotId = table.Column<int>(type: "INTEGER", nullable: false),
                    EbayItemId = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    EbayCatalogProductId = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    ListingType = table.Column<string>(type: "TEXT", nullable: false),
                    ListedPrice = table.Column<double>(type: "REAL", nullable: false),
                    SoldPrice = table.Column<double>(type: "REAL", nullable: true),
                    StartTime = table.Column<DateTime>(type: "TEXT", nullable: true),
                    EndTime = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AuctionDuration = table.Column<int>(type: "INTEGER", nullable: true),
                    BuyerUsername = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    LastSyncedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ErrorMessage = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayListings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EbayListings_Lots_LotId",
                        column: x => x.LotId,
                        principalTable: "Lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FlagResolutions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LotId = table.Column<int>(type: "INTEGER", nullable: false),
                    FlagReason = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    FixType = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    OriginalData = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ResolvedData = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ScanHash = table.Column<ulong>(type: "INTEGER", nullable: false),
                    Confidence = table.Column<double>(type: "REAL", nullable: true),
                    FixedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FlagResolutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FlagResolutions_Lots_LotId",
                        column: x => x.LotId,
                        principalTable: "Lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "KioskHolds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SessionId = table.Column<int>(type: "INTEGER", nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KioskHolds_KioskSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "KioskSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_KioskHolds_Lots_LotId",
                        column: x => x.LotId,
                        principalTable: "Lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SavedViewDefaults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: true),
                    Page = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ContainerId = table.Column<int>(type: "INTEGER", nullable: true),
                    GameKey = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    SavedViewId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedViewDefaults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SavedViewDefaults_SavedViews_SavedViewId",
                        column: x => x.SavedViewId,
                        principalTable: "SavedViews",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Sites",
                columns: new[] { "Id", "Description", "IsDefault", "Name", "SortOrder" },
                values: new object[] { 1, null, true, "Default", 0 });

            migrationBuilder.CreateIndex(
                name: "IX_BinderDividers_ContainerId_Page",
                table: "BinderDividers",
                columns: new[] { "ContainerId", "Page" });

            migrationBuilder.CreateIndex(
                name: "IX_BuyListEntries_Game_WantedQuantity",
                table: "BuyListEntries",
                columns: new[] { "Game", "WantedQuantity" });

            migrationBuilder.CreateIndex(
                name: "IX_BuyListEntries_SiteId",
                table: "BuyListEntries",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_CardListItems_CardListId",
                table: "CardListItems",
                column: "CardListId");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_Name",
                table: "Customers",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_DashboardLayouts_UserId",
                table: "DashboardLayouts",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeckBoxMissingCards_ContainerId_CardName",
                table: "DeckBoxMissingCards",
                columns: new[] { "ContainerId", "CardName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeckReturnReports_DeckBoxId_CreatedUtc",
                table: "DeckReturnReports",
                columns: new[] { "DeckBoxId", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DeckTypes_BuiltInKey",
                table: "DeckTypes",
                column: "BuiltInKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeckTypes_Game_Name",
                table: "DeckTypes",
                columns: new[] { "Game", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbayListings_EbayItemId",
                table: "EbayListings",
                column: "EbayItemId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayListings_LotId",
                table: "EbayListings",
                column: "LotId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbayListings_Status",
                table: "EbayListings",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_FlagResolutions_LotId",
                table: "FlagResolutions",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_IntakeLines_IntakeId",
                table: "IntakeLines",
                column: "IntakeId");

            migrationBuilder.CreateIndex(
                name: "IX_IntakeLines_LotId",
                table: "IntakeLines",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_CreatedAt",
                table: "Intakes",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_CreatedByUserId",
                table: "Intakes",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_CustomerId",
                table: "Intakes",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_SiteId",
                table: "Intakes",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_KioskDevices_SiteId",
                table: "KioskDevices",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_KioskHolds_LotId",
                table: "KioskHolds",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_KioskHolds_SessionId",
                table: "KioskHolds",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_KioskSessions_ActiveNameKey",
                table: "KioskSessions",
                column: "ActiveNameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KioskSessions_DeviceId",
                table: "KioskSessions",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_KioskSessions_Status",
                table: "KioskSessions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_LabelTemplates_Name",
                table: "LabelTemplates",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Listings_LotId",
                table: "Listings",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_Listings_Status",
                table: "Listings",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Lots_LocationId",
                table: "Lots",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_Lots_ProductId",
                table: "Lots",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_LotTags_TagId",
                table: "LotTags",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_Movements_OrderLineId",
                table: "Movements",
                column: "OrderLineId");

            migrationBuilder.CreateIndex(
                name: "IX_Movements_ProductId_Timestamp",
                table: "Movements",
                columns: new[] { "ProductId", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderEdits_OrderId",
                table: "OrderEdits",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_OrderId",
                table: "OrderLines",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CustomerId",
                table: "Orders",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_SiteId",
                table: "Orders",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Status",
                table: "Orders",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Products_Game_Category",
                table: "Products",
                columns: new[] { "Game", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_Game_GameCardId_Foil_FoilType",
                table: "Products",
                columns: new[] { "Game", "GameCardId", "Foil", "FoilType" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_Upc",
                table: "Products",
                column: "Upc");

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Name",
                table: "Roles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SavedSearches_GameKey",
                table: "SavedSearches",
                column: "GameKey");

            migrationBuilder.CreateIndex(
                name: "IX_SavedSearches_UserId_Context_GameKey_Kind",
                table: "SavedSearches",
                columns: new[] { "UserId", "Context", "GameKey", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_SavedViewDefaults_SavedViewId",
                table: "SavedViewDefaults",
                column: "SavedViewId");

            migrationBuilder.CreateIndex(
                name: "IX_SavedViewDefaults_UserId_Page_ContainerId_GameKey",
                table: "SavedViewDefaults",
                columns: new[] { "UserId", "Page", "ContainerId", "GameKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SavedViews_ContainerId",
                table: "SavedViews",
                column: "ContainerId");

            migrationBuilder.CreateIndex(
                name: "IX_SavedViews_Page_ContainerId_GameKey",
                table: "SavedViews",
                columns: new[] { "Page", "ContainerId", "GameKey" });

            migrationBuilder.CreateIndex(
                name: "IX_SavedViews_UserId",
                table: "SavedViews",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ScanBatches_Game_FolderKey_Status",
                table: "ScanBatches",
                columns: new[] { "Game", "FolderKey", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ScanBatches_Status_ClaimedByUserId",
                table: "ScanBatches",
                columns: new[] { "Status", "ClaimedByUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScanBatchItems_ContentHash",
                table: "ScanBatchItems",
                column: "ContentHash");

            migrationBuilder.CreateIndex(
                name: "IX_ScanBatchItems_ScanBatchId_State_Status",
                table: "ScanBatchItems",
                columns: new[] { "ScanBatchId", "State", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ScanDiagnosticEvents_EventType",
                table: "ScanDiagnosticEvents",
                column: "EventType");

            migrationBuilder.CreateIndex(
                name: "IX_ScanDiagnosticEvents_ScanHash",
                table: "ScanDiagnosticEvents",
                column: "ScanHash");

            migrationBuilder.CreateIndex(
                name: "IX_ScanDiagnosticEvents_SessionId",
                table: "ScanDiagnosticEvents",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_ScanValidationRules_Game_Name",
                table: "ScanValidationRules",
                columns: new[] { "Game", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SiteAccessGrants_PrincipalType_PrincipalId",
                table: "SiteAccessGrants",
                columns: new[] { "PrincipalType", "PrincipalId" });

            migrationBuilder.CreateIndex(
                name: "IX_SiteAccessGrants_SiteId_PrincipalType_PrincipalId",
                table: "SiteAccessGrants",
                columns: new[] { "SiteId", "PrincipalType", "PrincipalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sites_Name",
                table: "Sites",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StorageContainers_DeckTypeId",
                table: "StorageContainers",
                column: "DeckTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_StorageContainers_Name_Game_SiteId",
                table: "StorageContainers",
                columns: new[] { "Name", "Game", "SiteId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StorageContainers_SiteId",
                table: "StorageContainers",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_StorageLanes_ContainerId_Position",
                table: "StorageLanes",
                columns: new[] { "ContainerId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreCreditEntries_CustomerId",
                table: "StoreCreditEntries",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_TagRules_Game",
                table: "TagRules",
                column: "Game");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_RoleId",
                table: "Users",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Username",
                table: "Users",
                column: "Username",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BinderDividers");

            migrationBuilder.DropTable(
                name: "BuyListEntries");

            migrationBuilder.DropTable(
                name: "CardListItems");

            migrationBuilder.DropTable(
                name: "CardLists");

            migrationBuilder.DropTable(
                name: "DashboardLayouts");

            migrationBuilder.DropTable(
                name: "DeckBoxMissingCards");

            migrationBuilder.DropTable(
                name: "DeckReturnReports");

            migrationBuilder.DropTable(
                name: "EbayListings");

            migrationBuilder.DropTable(
                name: "FlagResolutions");

            migrationBuilder.DropTable(
                name: "IntakeLines");

            migrationBuilder.DropTable(
                name: "KioskDevices");

            migrationBuilder.DropTable(
                name: "KioskHolds");

            migrationBuilder.DropTable(
                name: "LabelTemplates");

            migrationBuilder.DropTable(
                name: "Listings");

            migrationBuilder.DropTable(
                name: "LotTags");

            migrationBuilder.DropTable(
                name: "MigrationState");

            migrationBuilder.DropTable(
                name: "MismatchLogs");

            migrationBuilder.DropTable(
                name: "Movements");

            migrationBuilder.DropTable(
                name: "OrderEdits");

            migrationBuilder.DropTable(
                name: "OrderLines");

            migrationBuilder.DropTable(
                name: "Orders");

            migrationBuilder.DropTable(
                name: "Roles");

            migrationBuilder.DropTable(
                name: "SavedSearches");

            migrationBuilder.DropTable(
                name: "SavedViewDefaults");

            migrationBuilder.DropTable(
                name: "ScanBatchItems");

            migrationBuilder.DropTable(
                name: "ScanDiagnosticEvents");

            migrationBuilder.DropTable(
                name: "ScanValidationRules");

            migrationBuilder.DropTable(
                name: "SiteAccessGrants");

            migrationBuilder.DropTable(
                name: "StorageLanes");

            migrationBuilder.DropTable(
                name: "StoreCreditEntries");

            migrationBuilder.DropTable(
                name: "TagRules");

            migrationBuilder.DropTable(
                name: "Trades");

            migrationBuilder.DropTable(
                name: "TradeSessions");

            migrationBuilder.DropTable(
                name: "UserPreferences");

            migrationBuilder.DropTable(
                name: "Intakes");

            migrationBuilder.DropTable(
                name: "KioskSessions");

            migrationBuilder.DropTable(
                name: "Lots");

            migrationBuilder.DropTable(
                name: "Tags");

            migrationBuilder.DropTable(
                name: "SavedViews");

            migrationBuilder.DropTable(
                name: "ScanBatches");

            migrationBuilder.DropTable(
                name: "Customers");

            migrationBuilder.DropTable(
                name: "Products");

            migrationBuilder.DropTable(
                name: "StorageContainers");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "DeckTypes");

            migrationBuilder.DropTable(
                name: "Sites");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCardNexusFinanceAndOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FinanceMissingScopes",
                table: "CardNexusSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastFinanceSyncAt",
                table: "CardNexusSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastFinanceSyncError",
                table: "CardNexusSettings",
                type: "TEXT",
                maxLength: 1000,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastOfferSyncAt",
                table: "CardNexusSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastOfferSyncError",
                table: "CardNexusSettings",
                type: "TEXT",
                maxLength: 1000,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "OfferMissingScopes",
                table: "CardNexusSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "OfferSyncRequestedAt",
                table: "CardNexusSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CardNexusBalances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    Available = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    Pending = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true, collation: "NOCASE"),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AwaitingShipmentCount = table.Column<int>(type: "INTEGER", nullable: false),
                    AwaitingShipmentValue = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    ShippedCount = table.Column<int>(type: "INTEGER", nullable: false),
                    ShippedValue = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    PendingFunds = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    StatsCurrency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true, collation: "NOCASE"),
                    StatsAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusBalances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusMonthlyReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    ReportId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    Month = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, collation: "NOCASE"),
                    SellerFees = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false, collation: "NOCASE"),
                    OrderCount = table.Column<int>(type: "INTEGER", nullable: false),
                    PurchaseCount = table.Column<int>(type: "INTEGER", nullable: false),
                    HasInvoice = table.Column<bool>(type: "INTEGER", nullable: false),
                    HasCsv = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SyncedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusMonthlyReports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusOffers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    OfferId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, collation: "NOCASE"),
                    BuyerUsername = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    ProposalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    ProposalBy = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true, collation: "NOCASE"),
                    OfferedAmount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    OriginalAmount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false, collation: "NOCASE"),
                    ItemCount = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalQuantity = table.Column<int>(type: "INTEGER", nullable: false),
                    AwaitingResponseFrom = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true, collation: "NOCASE"),
                    BuyerProposalCount = table.Column<int>(type: "INTEGER", nullable: false),
                    VoidReason = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Actions = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    LinesProposalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    Notified = table.Column<string>(type: "TEXT", maxLength: 220, nullable: true, collation: "NOCASE"),
                    SyncedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusOffers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusRefundEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CardNexusOrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    Goods = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Shipping = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusRefundEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CardNexusRefundEntries_CardNexusOrders_CardNexusOrderId",
                        column: x => x.CardNexusOrderId,
                        principalTable: "CardNexusOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusOfferLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CardNexusOfferId = table.Column<int>(type: "INTEGER", nullable: false),
                    ListingId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    ImageUrl = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    OriginalUnitPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    OfferedUnitPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusOfferLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CardNexusOfferLines_CardNexusOffers_CardNexusOfferId",
                        column: x => x.CardNexusOfferId,
                        principalTable: "CardNexusOffers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusBalances_SettingsId",
                table: "CardNexusBalances",
                column: "SettingsId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusMonthlyReports_SettingsId_ReportId",
                table: "CardNexusMonthlyReports",
                columns: new[] { "SettingsId", "ReportId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusOfferLines_CardNexusOfferId",
                table: "CardNexusOfferLines",
                column: "CardNexusOfferId");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusOffers_SettingsId_OfferId",
                table: "CardNexusOffers",
                columns: new[] { "SettingsId", "OfferId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusOffers_Status",
                table: "CardNexusOffers",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusRefundEntries_CardNexusOrderId",
                table: "CardNexusRefundEntries",
                column: "CardNexusOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusRefundEntries_CreatedAt",
                table: "CardNexusRefundEntries",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusRefundEntries_OrderId",
                table: "CardNexusRefundEntries",
                column: "OrderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CardNexusBalances");

            migrationBuilder.DropTable(
                name: "CardNexusMonthlyReports");

            migrationBuilder.DropTable(
                name: "CardNexusOfferLines");

            migrationBuilder.DropTable(
                name: "CardNexusRefundEntries");

            migrationBuilder.DropTable(
                name: "CardNexusOffers");

            migrationBuilder.DropColumn(
                name: "FinanceMissingScopes",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastFinanceSyncAt",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastFinanceSyncError",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastOfferSyncAt",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastOfferSyncError",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "OfferMissingScopes",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "OfferSyncRequestedAt",
                table: "CardNexusSettings");
        }
    }
}

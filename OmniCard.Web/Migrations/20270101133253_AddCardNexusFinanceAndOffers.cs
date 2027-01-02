using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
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
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastFinanceSyncAt",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastFinanceSyncError",
                table: "CardNexusSettings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastOfferSyncAt",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastOfferSyncError",
                table: "CardNexusSettings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OfferMissingScopes",
                table: "CardNexusSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OfferSyncRequestedAt",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CardNexusBalances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SettingsId = table.Column<int>(type: "int", nullable: false),
                    Available = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Pending = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AwaitingShipmentCount = table.Column<int>(type: "int", nullable: false),
                    AwaitingShipmentValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ShippedCount = table.Column<int>(type: "int", nullable: false),
                    ShippedValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PendingFunds = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    StatsCurrency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    StatsAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusBalances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusMonthlyReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SettingsId = table.Column<int>(type: "int", nullable: false),
                    ReportId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SellerFees = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    OrderCount = table.Column<int>(type: "int", nullable: false),
                    PurchaseCount = table.Column<int>(type: "int", nullable: false),
                    HasInvoice = table.Column<bool>(type: "bit", nullable: false),
                    HasCsv = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SyncedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusMonthlyReports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusOffers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SettingsId = table.Column<int>(type: "int", nullable: false),
                    OfferId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BuyerUsername = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ProposalId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ProposalBy = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    OfferedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OriginalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    ItemCount = table.Column<int>(type: "int", nullable: false),
                    TotalQuantity = table.Column<int>(type: "int", nullable: false),
                    AwaitingResponseFrom = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    BuyerProposalCount = table.Column<int>(type: "int", nullable: false),
                    VoidReason = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Actions = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    LinesProposalId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Notified = table.Column<string>(type: "nvarchar(220)", maxLength: 220, nullable: true),
                    SyncedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusOffers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusRefundEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CardNexusOrderId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    Goods = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Shipping = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CardNexusOfferId = table.Column<int>(type: "int", nullable: false),
                    ListingId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    OriginalUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OfferedUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true)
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

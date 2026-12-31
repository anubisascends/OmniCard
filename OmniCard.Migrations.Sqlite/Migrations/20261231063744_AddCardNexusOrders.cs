using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCardNexusOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CardNexusBuyerUsername",
                table: "Customers",
                type: "TEXT",
                maxLength: 200,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "CardNexusContactAsOf",
                table: "Customers",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastOrderSyncAt",
                table: "CardNexusSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastOrderSyncError",
                table: "CardNexusSettings",
                type: "TEXT",
                maxLength: 1000,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastWebhookAt",
                table: "CardNexusSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OrdersPlacedThrough",
                table: "CardNexusSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CardNexusOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrderNumber = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: true),
                    OrderCreatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AccountSiteId = table.Column<int>(type: "INTEGER", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false, collation: "NOCASE"),
                    PlacedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ShippedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ShipBy = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ShipsOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    ShippingManagedByCardNexus = table.Column<bool>(type: "INTEGER", nullable: false),
                    ShippingService = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true, collation: "NOCASE"),
                    UntrackedCloseAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    BuyerUsername = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    BuyerCountry = table.Column<string>(type: "TEXT", maxLength: 2, nullable: true, collation: "NOCASE"),
                    BuyerContactEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true, collation: "NOCASE"),
                    ShipToName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    ShipToAddress = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    ImportVatScheme = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true, collation: "NOCASE"),
                    ImportVatNumber = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false, collation: "NOCASE"),
                    Subtotal = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    ShippingAmount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    SellerFeePercent = table.Column<double>(type: "REAL", precision: 9, scale: 4, nullable: false),
                    SellerFee = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    PayoutAmount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    PayoutEligibleAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PaidOutAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Refunded = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    WebUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    CancelReason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    CancelAutoAcceptAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    FeesApplied = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    RefundNotified = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CancelHandled = table.Column<bool>(type: "INTEGER", nullable: false),
                    StampedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    StampAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    StampError = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    MissingSince = table.Column<DateTime>(type: "TEXT", nullable: true),
                    FirstSeenAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusOrders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusWebhookEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    Type = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    SettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    OrderNumber = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    ReceivedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Error = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusWebhookEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusOrderLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CardNexusOrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    Condition = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true, collation: "NOCASE"),
                    Language = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true, collation: "NOCASE"),
                    Finish = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    InventoryId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true, collation: "NOCASE"),
                    CustomId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true),
                    OrderLineId = table.Column<int>(type: "INTEGER", nullable: true),
                    UnlinkedQuantity = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusOrderLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CardNexusOrderLines_CardNexusOrders_CardNexusOrderId",
                        column: x => x.CardNexusOrderId,
                        principalTable: "CardNexusOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_CardNexusBuyerUsername",
                table: "Customers",
                column: "CardNexusBuyerUsername");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusOrderLines_CardNexusOrderId",
                table: "CardNexusOrderLines",
                column: "CardNexusOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusOrders_BuyerUsername",
                table: "CardNexusOrders",
                column: "BuyerUsername");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusOrders_OrderId",
                table: "CardNexusOrders",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusOrders_OrderNumber",
                table: "CardNexusOrders",
                column: "OrderNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusWebhookEvents_EventId",
                table: "CardNexusWebhookEvents",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusWebhookEvents_ProcessedAt",
                table: "CardNexusWebhookEvents",
                column: "ProcessedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CardNexusOrderLines");

            migrationBuilder.DropTable(
                name: "CardNexusWebhookEvents");

            migrationBuilder.DropTable(
                name: "CardNexusOrders");

            migrationBuilder.DropIndex(
                name: "IX_Customers_CardNexusBuyerUsername",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "CardNexusBuyerUsername",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "CardNexusContactAsOf",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "LastOrderSyncAt",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastOrderSyncError",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastWebhookAt",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "OrdersPlacedThrough",
                table: "CardNexusSettings");
        }
    }
}

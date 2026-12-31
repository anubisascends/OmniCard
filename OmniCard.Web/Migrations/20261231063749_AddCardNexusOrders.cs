using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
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
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CardNexusContactAsOf",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastOrderSyncAt",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastOrderSyncError",
                table: "CardNexusSettings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastWebhookAt",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OrdersPlacedThrough",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CardNexusOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: true),
                    OrderCreatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AccountSiteId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    PlacedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ShippedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ShipBy = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ShipsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ShippingManagedByCardNexus = table.Column<bool>(type: "bit", nullable: false),
                    ShippingService = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    UntrackedCloseAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BuyerUsername = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BuyerCountry = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: true),
                    BuyerContactEmail = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    ShipToName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ShipToAddress = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ImportVatScheme = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ImportVatNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ShippingAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SellerFeePercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: false),
                    SellerFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PayoutAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    PayoutEligibleAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PaidOutAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Refunded = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    WebUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CancelAutoAcceptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FeesApplied = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RefundNotified = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CancelHandled = table.Column<bool>(type: "bit", nullable: false),
                    StampedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StampAttempts = table.Column<int>(type: "int", nullable: false),
                    StampError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    MissingSince = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FirstSeenAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusOrders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusWebhookEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Type = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SettingsId = table.Column<int>(type: "int", nullable: false),
                    OrderNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusWebhookEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusOrderLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CardNexusOrderId = table.Column<int>(type: "int", nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Condition = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Language = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Finish = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    InventoryId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CustomId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    LotId = table.Column<int>(type: "int", nullable: true),
                    OrderLineId = table.Column<int>(type: "int", nullable: true),
                    UnlinkedQuantity = table.Column<int>(type: "int", nullable: false)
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

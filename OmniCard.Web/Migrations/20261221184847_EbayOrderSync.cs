using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class EbayOrderSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ConversionRate",
                table: "EbayListings",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EngagementSyncedAt",
                table: "EbayListings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ImpressionCount",
                table: "EbayListings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "OfferEligible",
                table: "EbayListings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "OfferSentAt",
                table: "EbayListings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ViewCount",
                table: "EbayListings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ViewSourcesJson",
                table: "EbayListings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WatchCount",
                table: "EbayListings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EbayContactAsOf",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EbayUsername",
                table: "Customers",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EbayFinanceTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TransactionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TransactionType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    TransactionStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    TransactionDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    FeeAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    EbayOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    PayoutId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Memo = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayFinanceTransactions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbayOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EbayOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: true),
                    OrderCreatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BuyerUsername = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastModifiedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FulfillmentStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    PaymentStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    CancelState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    PriceSubtotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PriceDiscount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Tax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CollectAndRemitTax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalFeeBasisAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalMarketplaceFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalDueSeller = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RefundTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaymentsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FulfillmentInstructionsType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ShipByDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MaxEstimatedDeliveryDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ShipToName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ShipToAddress = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    FromBestOffer = table.Column<bool>(type: "bit", nullable: false),
                    SoldViaAdCampaign = table.Column<bool>(type: "bit", nullable: false),
                    NetProceeds = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    FinanceFees = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ShippingLabelCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    PayoutId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    FeesApplied = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ShippingCostApplied = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    TrackingPushedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TrackingPushedNumber = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TrackingPushError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    TrackingPushAttempts = table.Column<int>(type: "int", nullable: false),
                    RefundNotified = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CancelHandled = table.Column<bool>(type: "bit", nullable: false),
                    FirstSeenAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayOrders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbayPayouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PayoutId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PayoutDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    TransactionCount = table.Column<int>(type: "int", nullable: false),
                    BankReference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Instrument = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NotifiedStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    FirstSeenAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayPayouts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbaySyncLog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Topic = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    NotificationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Ok = table.Column<bool>(type: "bit", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbaySyncLog", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ArgsJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Link = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Permission = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    SiteId = table.Column<int>(type: "int", nullable: true),
                    IsWarning = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbayOrderLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EbayOrderRowId = table.Column<int>(type: "int", nullable: false),
                    LineItemId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    LegacyItemId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Sku = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Title = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    LineItemCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Tax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CollectAndRemitTax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ShipByDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FromBestOffer = table.Column<bool>(type: "bit", nullable: false),
                    SoldViaAdCampaign = table.Column<bool>(type: "bit", nullable: false),
                    LotId = table.Column<int>(type: "int", nullable: true),
                    OrderLineId = table.Column<int>(type: "int", nullable: true),
                    UnmatchedQuantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayOrderLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EbayOrderLines_EbayOrders_EbayOrderRowId",
                        column: x => x.EbayOrderRowId,
                        principalTable: "EbayOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_EbayUsername",
                table: "Customers",
                column: "EbayUsername");

            migrationBuilder.CreateIndex(
                name: "IX_EbayFinanceTransactions_EbayOrderId",
                table: "EbayFinanceTransactions",
                column: "EbayOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayFinanceTransactions_PayoutId",
                table: "EbayFinanceTransactions",
                column: "PayoutId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayFinanceTransactions_TransactionId_TransactionType",
                table: "EbayFinanceTransactions",
                columns: new[] { "TransactionId", "TransactionType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrderLines_EbayOrderRowId",
                table: "EbayOrderLines",
                column: "EbayOrderRowId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrderLines_LineItemId",
                table: "EbayOrderLines",
                column: "LineItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrderLines_LotId",
                table: "EbayOrderLines",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrders_EbayOrderId",
                table: "EbayOrders",
                column: "EbayOrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrders_OrderId",
                table: "EbayOrders",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrders_PayoutId",
                table: "EbayOrders",
                column: "PayoutId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayPayouts_PayoutDate",
                table: "EbayPayouts",
                column: "PayoutDate");

            migrationBuilder.CreateIndex(
                name: "IX_EbayPayouts_PayoutId",
                table: "EbayPayouts",
                column: "PayoutId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbaySyncLog_At",
                table: "EbaySyncLog",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_EbaySyncLog_NotificationId",
                table: "EbaySyncLog",
                column: "NotificationId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_CreatedAt",
                table: "Notifications",
                column: "CreatedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EbayFinanceTransactions");

            migrationBuilder.DropTable(
                name: "EbayOrderLines");

            migrationBuilder.DropTable(
                name: "EbayPayouts");

            migrationBuilder.DropTable(
                name: "EbaySyncLog");

            migrationBuilder.DropTable(
                name: "Notifications");

            migrationBuilder.DropTable(
                name: "EbayOrders");

            migrationBuilder.DropIndex(
                name: "IX_Customers_EbayUsername",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "ConversionRate",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "EngagementSyncedAt",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "ImpressionCount",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "OfferEligible",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "OfferSentAt",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "ViewCount",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "ViewSourcesJson",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "WatchCount",
                table: "EbayListings");

            migrationBuilder.DropColumn(
                name: "EbayContactAsOf",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "EbayUsername",
                table: "Customers");
        }
    }
}

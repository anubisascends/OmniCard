using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class EbayOrderSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "ConversionRate",
                table: "EbayListings",
                type: "REAL",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EngagementSyncedAt",
                table: "EbayListings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ImpressionCount",
                table: "EbayListings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "OfferEligible",
                table: "EbayListings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "OfferSentAt",
                table: "EbayListings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ViewCount",
                table: "EbayListings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ViewSourcesJson",
                table: "EbayListings",
                type: "TEXT",
                maxLength: 500,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<int>(
                name: "WatchCount",
                table: "EbayListings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EbayContactAsOf",
                table: "Customers",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EbayUsername",
                table: "Customers",
                type: "TEXT",
                maxLength: 256,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.CreateTable(
                name: "EbayFinanceTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TransactionId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    TransactionType = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    TransactionStatus = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    TransactionDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Amount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    FeeAmount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false, collation: "NOCASE"),
                    EbayOrderId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    PayoutId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    Memo = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayFinanceTransactions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbayOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EbayOrderId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: true),
                    OrderCreatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    BuyerUsername = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    CreationDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastModifiedDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FulfillmentStatus = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    PaymentStatus = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    CancelState = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false, collation: "NOCASE"),
                    PriceSubtotal = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    DeliveryCost = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    PriceDiscount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Tax = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CollectAndRemitTax = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    TotalFeeBasisAmount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    TotalMarketplaceFee = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    TotalDueSeller = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    RefundTotal = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    PaymentsJson = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    FulfillmentInstructionsType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    ShipByDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    MaxEstimatedDeliveryDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ShipToName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    ShipToAddress = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    FromBestOffer = table.Column<bool>(type: "INTEGER", nullable: false),
                    SoldViaAdCampaign = table.Column<bool>(type: "INTEGER", nullable: false),
                    NetProceeds = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    FinanceFees = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    ShippingLabelCost = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    PayoutId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    FeesApplied = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    ShippingCostApplied = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    TrackingPushedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    TrackingPushedNumber = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true, collation: "NOCASE"),
                    TrackingPushError = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    TrackingPushAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    RefundNotified = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CancelHandled = table.Column<bool>(type: "INTEGER", nullable: false),
                    FirstSeenAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayOrders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbayPayouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PayoutId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    PayoutDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    Amount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false, collation: "NOCASE"),
                    TransactionCount = table.Column<int>(type: "INTEGER", nullable: false),
                    BankReference = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true, collation: "NOCASE"),
                    Instrument = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    NotifiedStatus = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    FirstSeenAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbayPayouts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbaySyncLog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    Topic = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    NotificationId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true, collation: "NOCASE"),
                    Ok = table.Column<bool>(type: "INTEGER", nullable: false),
                    Message = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbaySyncLog", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    ArgsJson = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false, collation: "NOCASE"),
                    Link = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true, collation: "NOCASE"),
                    Permission = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: true),
                    IsWarning = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EbayOrderLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EbayOrderRowId = table.Column<int>(type: "INTEGER", nullable: false),
                    LineItemId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    LegacyItemId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    Sku = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true, collation: "NOCASE"),
                    Title = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    LineItemCost = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Tax = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CollectAndRemitTax = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    ShipByDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    FromBestOffer = table.Column<bool>(type: "INTEGER", nullable: false),
                    SoldViaAdCampaign = table.Column<bool>(type: "INTEGER", nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true),
                    OrderLineId = table.Column<int>(type: "INTEGER", nullable: true),
                    UnmatchedQuantity = table.Column<int>(type: "INTEGER", nullable: false)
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

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCounterCheckout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OrderId",
                table: "StoreCreditEntries",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "CartDiscountAmount",
                table: "Orders",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "CartDiscountPercent",
                table: "Orders",
                type: "REAL",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CashierName",
                table: "Orders",
                type: "TEXT",
                maxLength: 256,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<int>(
                name: "CashierUserId",
                table: "Orders",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "Orders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DiscountTotal",
                table: "Orders",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<bool>(
                name: "PricesIncludeTax",
                table: "Orders",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "TaxExempt",
                table: "Orders",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TaxLabel",
                table: "Orders",
                type: "TEXT",
                maxLength: 64,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<double>(
                name: "TaxRate",
                table: "Orders",
                type: "REAL",
                precision: 9,
                scale: 4,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "TaxTotal",
                table: "Orders",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "CartDiscountShare",
                table: "OrderLines",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "DiscountAmount",
                table: "OrderLines",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<string>(
                name: "FoilTypeSnapshot",
                table: "OrderLines",
                type: "TEXT",
                maxLength: 64,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<int>(
                name: "GiftCardId",
                table: "OrderLines",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LanguageSnapshot",
                table: "OrderLines",
                type: "TEXT",
                maxLength: 16,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<int>(
                name: "PriceOverriddenByUserId",
                table: "OrderLines",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ShelfPrice",
                table: "OrderLines",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Taxable",
                table: "OrderLines",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<double>(
                name: "UnitCostSnapshot",
                table: "OrderLines",
                type: "REAL",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TaxExempt",
                table: "Customers",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "GiftCards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Code = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Disabled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GiftCards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OrderPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    Tender = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Amount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Tendered = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    Reference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true, collation: "NOCASE"),
                    GiftCardId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderPayments_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GiftCardEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GiftCardId = table.Column<int>(type: "INTEGER", nullable: false),
                    Amount = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GiftCardEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GiftCardEntries_GiftCards_GiftCardId",
                        column: x => x.GiftCardId,
                        principalTable: "GiftCards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreCreditEntries_OrderId",
                table: "StoreCreditEntries",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_GiftCardEntries_GiftCardId",
                table: "GiftCardEntries",
                column: "GiftCardId");

            migrationBuilder.CreateIndex(
                name: "IX_GiftCardEntries_OrderId",
                table: "GiftCardEntries",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_GiftCards_Code",
                table: "GiftCards",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderPayments_OrderId",
                table: "OrderPayments",
                column: "OrderId");

            // Lines sold before snapshots: take the cost and language from their lot where it still exists, so a
            // return restocks at the right cost.
            migrationBuilder.Sql(
                """
                UPDATE OrderLines SET
                    UnitCostSnapshot = (SELECT l.UnitCost FROM Lots l WHERE l.Id = OrderLines.LotId),
                    LanguageSnapshot = (SELECT l.Language FROM Lots l WHERE l.Id = OrderLines.LotId)
                WHERE LotId IS NOT NULL AND EXISTS (SELECT 1 FROM Lots l WHERE l.Id = OrderLines.LotId)
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GiftCardEntries");

            migrationBuilder.DropTable(
                name: "OrderPayments");

            migrationBuilder.DropTable(
                name: "GiftCards");

            migrationBuilder.DropIndex(
                name: "IX_StoreCreditEntries_OrderId",
                table: "StoreCreditEntries");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "StoreCreditEntries");

            migrationBuilder.DropColumn(
                name: "CartDiscountAmount",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CartDiscountPercent",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CashierName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CashierUserId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DiscountTotal",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricesIncludeTax",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxExempt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxLabel",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxRate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxTotal",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CartDiscountShare",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "FoilTypeSnapshot",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "GiftCardId",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "LanguageSnapshot",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "PriceOverriddenByUserId",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "ShelfPrice",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "Taxable",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "UnitCostSnapshot",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "TaxExempt",
                table: "Customers");
        }
    }
}

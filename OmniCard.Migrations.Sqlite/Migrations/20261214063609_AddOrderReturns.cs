using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReturnId",
                table: "OrderPayments",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LocationIdSnapshot",
                table: "OrderLines",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SectionSnapshot",
                table: "OrderLines",
                type: "TEXT",
                maxLength: 100,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.CreateTable(
                name: "OrderReturns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true, collation: "NOCASE"),
                    RefundTotal = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    IsVoid = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderReturns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderReturns_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OrderReturnLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ReturnId = table.Column<int>(type: "INTEGER", nullable: false),
                    OrderLineId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    Refund = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    Restocked = table.Column<bool>(type: "INTEGER", nullable: false),
                    RestockLotId = table.Column<int>(type: "INTEGER", nullable: true),
                    LocationName = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderReturnLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderReturnLines_OrderReturns_ReturnId",
                        column: x => x.ReturnId,
                        principalTable: "OrderReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderPayments_ReturnId",
                table: "OrderPayments",
                column: "ReturnId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderReturnLines_OrderLineId",
                table: "OrderReturnLines",
                column: "OrderLineId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderReturnLines_ReturnId",
                table: "OrderReturnLines",
                column: "ReturnId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderReturns_OrderId",
                table: "OrderReturns",
                column: "OrderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderReturnLines");

            migrationBuilder.DropTable(
                name: "OrderReturns");

            migrationBuilder.DropIndex(
                name: "IX_OrderPayments_ReturnId",
                table: "OrderPayments");

            migrationBuilder.DropColumn(
                name: "ReturnId",
                table: "OrderPayments");

            migrationBuilder.DropColumn(
                name: "LocationIdSnapshot",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "SectionSnapshot",
                table: "OrderLines");
        }
    }
}

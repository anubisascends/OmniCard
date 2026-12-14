using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderLineStockRecorded : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "StockRecordedAt",
                table: "OrderLines",
                type: "TEXT",
                nullable: true);

            // Lines that already left inventory: every line of a shipped or completed order, and any line with a
            // Sell movement (an order moved back after shipping). Shipping them again must not sell them twice.
            migrationBuilder.Sql(
                """
                UPDATE OrderLines
                SET StockRecordedAt = (SELECT COALESCE(o.ShippedAt, o.CreatedAt) FROM Orders o WHERE o.Id = OrderLines.OrderId)
                WHERE OrderId IN (SELECT Id FROM Orders WHERE Status IN ('Shipped', 'Completed'))
                   OR Id IN (SELECT OrderLineId FROM Movements WHERE Type = 'Sell' AND OrderLineId IS NOT NULL)
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StockRecordedAt",
                table: "OrderLines");
        }
    }
}

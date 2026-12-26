using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreCreditBalance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "BalanceAfter",
                table: "StoreCreditEntries",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "StoreCreditEntries",
                type: "TEXT",
                maxLength: 24,
                nullable: false,
                defaultValue: "ManualAdjustment");

            migrationBuilder.AddColumn<double>(
                name: "StoreCreditBalance",
                table: "Customers",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            // Every ledger so far: each entry's running balance and what it was for, then the customers' balances.
            // Entry ids follow the order they were made in.
            migrationBuilder.Sql("UPDATE StoreCreditEntries SET " +
                "BalanceAfter = ROUND((SELECT SUM(p.Amount) FROM StoreCreditEntries p WHERE p.CustomerId = StoreCreditEntries.CustomerId AND p.Id <= StoreCreditEntries.Id), 2), " +
                "Type = CASE WHEN IntakeId IS NOT NULL THEN 'TradeInBuylist' " +
                "WHEN OrderId IS NULL THEN 'ManualAdjustment' " +
                "WHEN Amount < 0 THEN 'OrderRedemption' " +
                "WHEN Reason LIKE '%voided%' OR Reason LIKE 'Payment taken off%' THEN 'OrderVoidReversal' " +
                "ELSE 'ReturnRefund' END");
            migrationBuilder.Sql("UPDATE Customers SET StoreCreditBalance = " +
                "ROUND((SELECT SUM(e.Amount) FROM StoreCreditEntries e WHERE e.CustomerId = Customers.Id), 2) " +
                "WHERE Id IN (SELECT CustomerId FROM StoreCreditEntries)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BalanceAfter",
                table: "StoreCreditEntries");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "StoreCreditEntries");

            migrationBuilder.DropColumn(
                name: "StoreCreditBalance",
                table: "Customers");
        }
    }
}

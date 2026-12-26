using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreCreditBalance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BalanceAfter",
                table: "StoreCreditEntries",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "StoreCreditEntries",
                type: "nvarchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "ManualAdjustment");

            migrationBuilder.AddColumn<decimal>(
                name: "StoreCreditBalance",
                table: "Customers",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Every ledger so far: each entry's running balance and what it was for, then the customers' balances.
            // Entry ids follow the order they were made in.
            migrationBuilder.Sql("UPDATE StoreCreditEntries SET " +
                "BalanceAfter = (SELECT SUM(p.Amount) FROM StoreCreditEntries p WHERE p.CustomerId = StoreCreditEntries.CustomerId AND p.Id <= StoreCreditEntries.Id), " +
                "Type = CASE WHEN IntakeId IS NOT NULL THEN 'TradeInBuylist' " +
                "WHEN OrderId IS NULL THEN 'ManualAdjustment' " +
                "WHEN Amount < 0 THEN 'OrderRedemption' " +
                "WHEN Reason LIKE '%voided%' OR Reason LIKE 'Payment taken off%' THEN 'OrderVoidReversal' " +
                "ELSE 'ReturnRefund' END");
            migrationBuilder.Sql("UPDATE Customers SET StoreCreditBalance = " +
                "(SELECT SUM(e.Amount) FROM StoreCreditEntries e WHERE e.CustomerId = Customers.Id) " +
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

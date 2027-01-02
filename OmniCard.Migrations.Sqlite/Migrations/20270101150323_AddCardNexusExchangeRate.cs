using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCardNexusExchangeRate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "ExchangeRate",
                table: "CardNexusOrders",
                type: "REAL",
                precision: 18,
                scale: 8,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "CardNexusOrders");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddSlabOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IncludeSlabs",
                table: "CustomerBuyListItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IncludeSlabs",
                table: "BuyListEntries",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IncludeSlabs",
                table: "CustomerBuyListItems");

            migrationBuilder.DropColumn(
                name: "IncludeSlabs",
                table: "BuyListEntries");
        }
    }
}

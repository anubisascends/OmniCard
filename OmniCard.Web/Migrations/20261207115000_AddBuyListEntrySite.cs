using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddBuyListEntrySite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SiteId",
                table: "BuyListEntries",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BuyListEntries_SiteId",
                table: "BuyListEntries",
                column: "SiteId");

            migrationBuilder.AddForeignKey(
                name: "FK_BuyListEntries_Sites_SiteId",
                table: "BuyListEntries",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BuyListEntries_Sites_SiteId",
                table: "BuyListEntries");

            migrationBuilder.DropIndex(
                name: "IX_BuyListEntries_SiteId",
                table: "BuyListEntries");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "BuyListEntries");
        }
    }
}

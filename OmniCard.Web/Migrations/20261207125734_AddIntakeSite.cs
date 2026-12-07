using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddIntakeSite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SiteId",
                table: "Intakes",
                type: "int",
                nullable: false,
                defaultValue: 1);

            // Past buys belong to the site of the location they went into (a deleted location → Default).
            migrationBuilder.Sql(
                "UPDATE i SET i.SiteId = sc.SiteId FROM Intakes i JOIN StorageContainers sc ON sc.Id = i.LocationId;");

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_SiteId",
                table: "Intakes",
                column: "SiteId");

            migrationBuilder.AddForeignKey(
                name: "FK_Intakes_Sites_SiteId",
                table: "Intakes",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Intakes_Sites_SiteId",
                table: "Intakes");

            migrationBuilder.DropIndex(
                name: "IX_Intakes_SiteId",
                table: "Intakes");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "Intakes");
        }
    }
}

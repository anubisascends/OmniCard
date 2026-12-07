using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderAndKioskSites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SiteId",
                table: "Orders",
                type: "int",
                nullable: false,
                defaultValue: 1);

            // Existing orders go to the site most of their copies sit in; an order with no copy left to
            // look at (shipped and gone, or never had lines) stays at the default site (1).
            migrationBuilder.Sql(@"
UPDATE o SET o.SiteId = x.SiteId
FROM Orders o
CROSS APPLY (
    SELECT TOP 1 sc.SiteId
    FROM OrderLines l
    JOIN Lots lot ON lot.Id = l.LotId
    JOIN StorageContainers sc ON sc.Id = lot.LocationId
    WHERE l.OrderId = o.Id
    GROUP BY sc.SiteId
    ORDER BY SUM(l.Quantity) DESC, sc.SiteId
) x;");

            migrationBuilder.AddColumn<bool>(
                name: "SearchOtherSites",
                table: "KioskDevices",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SiteId",
                table: "KioskDevices",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_SiteId",
                table: "Orders",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_KioskDevices_SiteId",
                table: "KioskDevices",
                column: "SiteId");

            migrationBuilder.AddForeignKey(
                name: "FK_KioskDevices_Sites_SiteId",
                table: "KioskDevices",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Sites_SiteId",
                table: "Orders",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_KioskDevices_Sites_SiteId",
                table: "KioskDevices");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Sites_SiteId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_SiteId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_KioskDevices_SiteId",
                table: "KioskDevices");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "SearchOtherSites",
                table: "KioskDevices");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "KioskDevices");
        }
    }
}

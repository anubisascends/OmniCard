using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DepartmentId",
                table: "Products",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DepartmentId",
                table: "OrderLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepartmentNameSnapshot",
                table: "OrderLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxAmount",
                table: "OrderLines",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxRatePercent",
                table: "OrderLines",
                type: "decimal(7,4)",
                precision: 7,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SystemKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TaxRatePercent = table.Column<decimal>(type: "decimal(7,4)", precision: 7, scale: 4, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "Departments",
                columns: new[] { "Id", "CreatedAt", "Description", "IsActive", "Name", "SortOrder", "SystemKey", "TaxRatePercent", "UpdatedAt" },
                values: new object[,]
                {
                    { 1, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Individual cards pulled from inventory and collections.", true, "TCG Singles", 0, "tcg_singles", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 2, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Booster boxes, packs, bundles, starter decks, cases.", true, "TCG Sealed", 1, "tcg_sealed", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 3, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Sleeves, binders, deck boxes, playmats, toploaders.", true, "Accessories & Supplies", 2, "accessories", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 4, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "PSA, BGS, CGC and other graded cards.", true, "Graded / Slabs", 3, "graded", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 5, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Prerelease entries, FNM, local tournament fees.", true, "Events & Tournaments", 4, "events", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 6, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Board games, RPGs, miniatures, dice.", true, "Board Games & Tabletop", 5, "tabletop", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 7, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Concessions and refreshments.", true, "Snacks & Drinks", 6, "concessions", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 8, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Unsorted bulk, mystery boxes, curated lots.", true, "Bulk & Lots", 7, "bulk", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 9, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "Fallback for uncategorized items.", true, "Other / Miscellaneous", 8, "misc", null, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Products_DepartmentId",
                table: "Products",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_SystemKey",
                table: "Departments",
                column: "SystemKey",
                unique: true,
                filter: "[SystemKey] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Products_Departments_DepartmentId",
                table: "Products",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Products_Departments_DepartmentId",
                table: "Products");

            migrationBuilder.DropTable(
                name: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Products_DepartmentId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "DepartmentNameSnapshot",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "TaxAmount",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "TaxRatePercent",
                table: "OrderLines");
        }
    }
}

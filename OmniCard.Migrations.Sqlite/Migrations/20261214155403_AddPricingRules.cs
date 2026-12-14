using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddPricingRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SellPriceLocked",
                table: "Products",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PriceLocked",
                table: "Listings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PricingRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: true),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    Query = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false, collation: "NOCASE"),
                    Applies = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Base = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Percent = table.Column<double>(type: "REAL", precision: 9, scale: 2, nullable: false),
                    Floor = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    Ceiling = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    Rounding = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ConditionPercents = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    FoilPercent = table.Column<double>(type: "REAL", precision: 9, scale: 2, nullable: true),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PricingRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RepriceRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UserId = table.Column<int>(type: "INTEGER", nullable: true),
                    Automatic = table.Column<bool>(type: "INTEGER", nullable: false),
                    Changed = table.Column<int>(type: "INTEGER", nullable: false),
                    Failed = table.Column<int>(type: "INTEGER", nullable: false),
                    ManualUpdates = table.Column<int>(type: "INTEGER", nullable: false),
                    Lines = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepriceRuns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PricingRules_Game_Position",
                table: "PricingRules",
                columns: new[] { "Game", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_RepriceRuns_At",
                table: "RepriceRuns",
                column: "At");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PricingRules");

            migrationBuilder.DropTable(
                name: "RepriceRuns");

            migrationBuilder.DropColumn(
                name: "SellPriceLocked",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PriceLocked",
                table: "Listings");
        }
    }
}

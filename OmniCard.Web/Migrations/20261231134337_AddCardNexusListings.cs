using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddCardNexusListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastNightlyReconcileAt",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastStockSyncAt",
                table: "CardNexusSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastStockSyncError",
                table: "CardNexusSettings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NightlyReconcile",
                table: "CardNexusSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CardNexusBulkJobs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SettingsId = table.Column<int>(type: "int", nullable: false),
                    JobId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsNightly = table.Column<bool>(type: "bit", nullable: false),
                    StartedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Total = table.Column<int>(type: "int", nullable: false),
                    Succeeded = table.Column<int>(type: "int", nullable: false),
                    Failed = table.Column<int>(type: "int", nullable: false),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ErrorsJson = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusBulkJobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusListings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LotId = table.Column<int>(type: "int", nullable: false),
                    CustomId = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    IsListed = table.Column<bool>(type: "bit", nullable: false),
                    SettingsId = table.Column<int>(type: "int", nullable: true),
                    InventoryLineId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Identity = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    CardNexusProductId = table.Column<long>(type: "bigint", nullable: true),
                    Finish = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    Language = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    TargetPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ListedPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ListedCurrency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    LastSyncedQuantity = table.Column<int>(type: "int", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NeedsCheck = table.Column<bool>(type: "bit", nullable: false),
                    SettleUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusListings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusPushes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SettingsId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusPushes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusBulkJobs_SettingsId_StartedAt",
                table: "CardNexusBulkJobs",
                columns: new[] { "SettingsId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusListings_LotId",
                table: "CardNexusListings",
                column: "LotId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusListings_SettingsId",
                table: "CardNexusListings",
                column: "SettingsId");

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusPushes_SettingsId",
                table: "CardNexusPushes",
                column: "SettingsId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CardNexusBulkJobs");

            migrationBuilder.DropTable(
                name: "CardNexusListings");

            migrationBuilder.DropTable(
                name: "CardNexusPushes");

            migrationBuilder.DropColumn(
                name: "LastNightlyReconcileAt",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastStockSyncAt",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "LastStockSyncError",
                table: "CardNexusSettings");

            migrationBuilder.DropColumn(
                name: "NightlyReconcile",
                table: "CardNexusSettings");
        }
    }
}

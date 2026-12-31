using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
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
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastStockSyncAt",
                table: "CardNexusSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastStockSyncError",
                table: "CardNexusSettings",
                type: "TEXT",
                maxLength: 1000,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<bool>(
                name: "NightlyReconcile",
                table: "CardNexusSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CardNexusBulkJobs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    JobId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true, collation: "NOCASE"),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    IsNightly = table.Column<bool>(type: "INTEGER", nullable: false),
                    StartedBy = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Total = table.Column<int>(type: "INTEGER", nullable: false),
                    Succeeded = table.Column<int>(type: "INTEGER", nullable: false),
                    Failed = table.Column<int>(type: "INTEGER", nullable: false),
                    Error = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    RowsJson = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    ErrorsJson = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusBulkJobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusListings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LotId = table.Column<int>(type: "INTEGER", nullable: false),
                    CustomId = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false, collation: "NOCASE"),
                    IsListed = table.Column<bool>(type: "INTEGER", nullable: false),
                    SettingsId = table.Column<int>(type: "INTEGER", nullable: true),
                    InventoryLineId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true, collation: "NOCASE"),
                    Identity = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true, collation: "NOCASE"),
                    CardNexusProductId = table.Column<long>(type: "INTEGER", nullable: true),
                    Finish = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true, collation: "NOCASE"),
                    Language = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true, collation: "NOCASE"),
                    Price = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    TargetPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    ListedPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    ListedCurrency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true, collation: "NOCASE"),
                    LastSyncedQuantity = table.Column<int>(type: "INTEGER", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    NeedsCheck = table.Column<bool>(type: "INTEGER", nullable: false),
                    SettleUntil = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ErrorCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    Error = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    NextAttemptAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusListings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardNexusPushes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    Body = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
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

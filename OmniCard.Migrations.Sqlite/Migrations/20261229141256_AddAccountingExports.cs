using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountingExports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccountingAccountMappings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Account = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false, collation: "NOCASE"),
                    Code = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true, collation: "NOCASE"),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedByName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountingAccountMappings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AccountingDepartmentRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DepartmentId = table.Column<int>(type: "INTEGER", nullable: false),
                    Account = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountingDepartmentRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountingDepartmentRules_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountingExportBatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    StartDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    SiteIds = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE"),
                    Format = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Granularity = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    TotalDebits = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    TotalCredits = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    RowCount = table.Column<int>(type: "INTEGER", nullable: false),
                    IsReExport = table.Column<bool>(type: "INTEGER", nullable: false),
                    ExportedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    ExportedByName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    ExportedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountingExportBatches", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountingAccountMappings_Account",
                table: "AccountingAccountMappings",
                column: "Account",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountingDepartmentRules_DepartmentId",
                table: "AccountingDepartmentRules",
                column: "DepartmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountingExportBatches_StartDate_EndDate",
                table: "AccountingExportBatches",
                columns: new[] { "StartDate", "EndDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountingAccountMappings");

            migrationBuilder.DropTable(
                name: "AccountingDepartmentRules");

            migrationBuilder.DropTable(
                name: "AccountingExportBatches");
        }
    }
}

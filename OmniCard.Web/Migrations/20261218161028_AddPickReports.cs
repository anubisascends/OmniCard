using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddPickReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PickReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SiteId = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PickReports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PickReportLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PickReportId = table.Column<int>(type: "int", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    LotId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Game = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SetCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CollectorNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Condition = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Foil = table.Column<bool>(type: "bit", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    DaysAging = table.Column<int>(type: "int", nullable: false),
                    SourceLocationId = table.Column<int>(type: "int", nullable: true),
                    SourceLocationName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    SourceSection = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SourcePage = table.Column<int>(type: "int", nullable: true),
                    SourceSlot = table.Column<int>(type: "int", nullable: true),
                    SourceSiteId = table.Column<int>(type: "int", nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    DestinationLocationId = table.Column<int>(type: "int", nullable: true),
                    DestinationLocationName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    DestinationSection = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    MovedLotId = table.Column<int>(type: "int", nullable: true),
                    MovedQuantity = table.Column<int>(type: "int", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VerifiedByUserId = table.Column<int>(type: "int", nullable: true),
                    VerifiedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PickReportLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PickReportLines_PickReports_PickReportId",
                        column: x => x.PickReportId,
                        principalTable: "PickReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PickReportLines_PickReportId",
                table: "PickReportLines",
                column: "PickReportId");

            migrationBuilder.CreateIndex(
                name: "IX_PickReportLines_SourceSiteId",
                table: "PickReportLines",
                column: "SourceSiteId");

            migrationBuilder.CreateIndex(
                name: "IX_PickReports_Code",
                table: "PickReports",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PickReports_CreatedAt",
                table: "PickReports",
                column: "CreatedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PickReportLines");

            migrationBuilder.DropTable(
                name: "PickReports");
        }
    }
}

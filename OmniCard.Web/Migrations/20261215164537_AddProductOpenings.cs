using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddProductOpenings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OpeningId",
                table: "Movements",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WriteOffId",
                table: "Movements",
                type: "int",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "Lots",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "InventoryWriteOffs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Game = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    LotId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    UnitMarket = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    RecipientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SiteId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryWriteOffs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductContents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ChildProductId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductContents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductContents_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductOpenings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SourceLotId = table.Column<int>(type: "int", nullable: true),
                    SourceLocationId = table.Column<int>(type: "int", nullable: true),
                    SourceSection = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TotalCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Split = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    SiteId = table.Column<int>(type: "int", nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OpenedByUserId = table.Column<int>(type: "int", nullable: true),
                    OpenedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UndoneAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UndoneByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductOpenings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductOpeningOutputs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OpeningId = table.Column<int>(type: "int", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    LotId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductOpeningOutputs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductOpeningOutputs_ProductOpenings_OpeningId",
                        column: x => x.OpeningId,
                        principalTable: "ProductOpenings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Movements_OpeningId",
                table: "Movements",
                column: "OpeningId");

            migrationBuilder.CreateIndex(
                name: "IX_Movements_WriteOffId",
                table: "Movements",
                column: "WriteOffId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryWriteOffs_CreatedAt",
                table: "InventoryWriteOffs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryWriteOffs_CustomerId",
                table: "InventoryWriteOffs",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryWriteOffs_SiteId",
                table: "InventoryWriteOffs",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductContents_ProductId",
                table: "ProductContents",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductOpeningOutputs_LotId",
                table: "ProductOpeningOutputs",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductOpeningOutputs_OpeningId",
                table: "ProductOpeningOutputs",
                column: "OpeningId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductOpenings_OpenedAt",
                table: "ProductOpenings",
                column: "OpenedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ProductOpenings_ProductId",
                table: "ProductOpenings",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductOpenings_SiteId",
                table: "ProductOpenings",
                column: "SiteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryWriteOffs");

            migrationBuilder.DropTable(
                name: "ProductContents");

            migrationBuilder.DropTable(
                name: "ProductOpeningOutputs");

            migrationBuilder.DropTable(
                name: "ProductOpenings");

            migrationBuilder.DropIndex(
                name: "IX_Movements_OpeningId",
                table: "Movements");

            migrationBuilder.DropIndex(
                name: "IX_Movements_WriteOffId",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "OpeningId",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "WriteOffId",
                table: "Movements");

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "Lots",
                type: "decimal(18,2)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);
        }
    }
}

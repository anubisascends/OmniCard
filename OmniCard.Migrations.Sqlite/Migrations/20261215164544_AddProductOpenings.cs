using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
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
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WriteOffId",
                table: "Movements",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InventoryWriteOffs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false, collation: "NOCASE"),
                    Category = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    UnitCost = table.Column<double>(type: "REAL", precision: 18, scale: 4, nullable: true),
                    UnitMarket = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: true),
                    RecipientName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryWriteOffs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductContents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ChildProductId = table.Column<int>(type: "INTEGER", nullable: true),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false)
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
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false, collation: "NOCASE"),
                    SourceLotId = table.Column<int>(type: "INTEGER", nullable: true),
                    SourceLocationId = table.Column<int>(type: "INTEGER", nullable: true),
                    SourceSection = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitCost = table.Column<double>(type: "REAL", precision: 18, scale: 4, nullable: false),
                    TotalCost = table.Column<double>(type: "REAL", precision: 18, scale: 4, nullable: false),
                    Split = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    OpenedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    OpenedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    UndoneAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    UndoneByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductOpenings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductOpeningOutputs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OpeningId = table.Column<int>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false, collation: "NOCASE"),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitCost = table.Column<double>(type: "REAL", precision: 18, scale: 4, nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true)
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
        }
    }
}

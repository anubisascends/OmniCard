using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddLocationTypesAndMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LocationTypeId",
                table: "StorageContainers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LocationMovements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FromLocationId = table.Column<int>(type: "INTEGER", nullable: true),
                    FromLocationName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    ToLocationId = table.Column<int>(type: "INTEGER", nullable: true),
                    ToLocationName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    IsNewStock = table.Column<bool>(type: "INTEGER", nullable: false),
                    MovedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    MovedByUserName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    MovedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SourceAction = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    LastEditedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    LastEditedByUserName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    LastEditedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastEditReason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationMovements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LocationTypeDefinitions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false, collation: "NOCASE"),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SystemKey = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationTypeDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LocationMovementEdits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LocationMovementId = table.Column<int>(type: "INTEGER", nullable: false),
                    EditedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EditedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    EditedByUserName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false, collation: "NOCASE"),
                    ChangesJson = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationMovementEdits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LocationMovementEdits_LocationMovements_LocationMovementId",
                        column: x => x.LocationMovementId,
                        principalTable: "LocationMovements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LocationMovementItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LocationMovementId = table.Column<int>(type: "INTEGER", nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: true),
                    ItemNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    DetailSnapshot = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    Department = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    IsRemoved = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationMovementItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LocationMovementItems_LocationMovements_LocationMovementId",
                        column: x => x.LocationMovementId,
                        principalTable: "LocationMovements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LocationMovementItems_Lots_LotId",
                        column: x => x.LotId,
                        principalTable: "Lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "LocationTypeDepartmentRules",
                columns: table => new
                {
                    LocationTypeId = table.Column<int>(type: "INTEGER", nullable: false),
                    Department = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationTypeDepartmentRules", x => new { x.LocationTypeId, x.Department });
                    table.ForeignKey(
                        name: "FK_LocationTypeDepartmentRules_LocationTypeDefinitions_LocationTypeId",
                        column: x => x.LocationTypeId,
                        principalTable: "LocationTypeDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "LocationTypeDefinitions",
                columns: new[] { "Id", "CreatedAt", "IsActive", "Kind", "Name", "SortOrder", "SystemKey", "UpdatedAt" },
                values: new object[,]
                {
                    { 1, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), true, "Bulk", "Bulk", 0, "Bulk", new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 2, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), true, "Binder", "Binder", 1, "Binder", new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 3, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), true, "Box", "Box", 2, "Box", new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 4, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), true, "DeckBox", "Deck Box", 3, "DeckBox", new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 5, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), true, "DisplayCase", "Display Case", 4, "DisplayCase", new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            // Every existing location gets the seeded type that matches what it already is; an unknown value becomes Bulk.
            migrationBuilder.Sql("""
                UPDATE StorageContainers SET LocationTypeId = CASE ContainerType
                    WHEN 'Binder' THEN 2 WHEN 'Box' THEN 3 WHEN 'DeckBox' THEN 4 WHEN 'DisplayCase' THEN 5 ELSE 1 END
                WHERE LocationTypeId IS NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_StorageContainers_LocationTypeId",
                table: "StorageContainers",
                column: "LocationTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationMovementEdits_LocationMovementId",
                table: "LocationMovementEdits",
                column: "LocationMovementId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationMovementItems_LocationMovementId",
                table: "LocationMovementItems",
                column: "LocationMovementId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationMovementItems_LotId",
                table: "LocationMovementItems",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationMovements_FromLocationId",
                table: "LocationMovements",
                column: "FromLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationMovements_MovedAt",
                table: "LocationMovements",
                column: "MovedAt");

            migrationBuilder.CreateIndex(
                name: "IX_LocationMovements_MovedByUserId",
                table: "LocationMovements",
                column: "MovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationMovements_ToLocationId",
                table: "LocationMovements",
                column: "ToLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationTypeDefinitions_Name",
                table: "LocationTypeDefinitions",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LocationTypeDefinitions_SystemKey",
                table: "LocationTypeDefinitions",
                column: "SystemKey",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_StorageContainers_LocationTypeDefinitions_LocationTypeId",
                table: "StorageContainers",
                column: "LocationTypeId",
                principalTable: "LocationTypeDefinitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StorageContainers_LocationTypeDefinitions_LocationTypeId",
                table: "StorageContainers");

            migrationBuilder.DropTable(
                name: "LocationMovementEdits");

            migrationBuilder.DropTable(
                name: "LocationMovementItems");

            migrationBuilder.DropTable(
                name: "LocationTypeDepartmentRules");

            migrationBuilder.DropTable(
                name: "LocationMovements");

            migrationBuilder.DropTable(
                name: "LocationTypeDefinitions");

            migrationBuilder.DropIndex(
                name: "IX_StorageContainers_LocationTypeId",
                table: "StorageContainers");

            migrationBuilder.DropColumn(
                name: "LocationTypeId",
                table: "StorageContainers");
        }
    }
}

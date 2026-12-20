using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerHolds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerBuyListItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: false),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    MatchName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    GameCardId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false, collation: "NOCASE"),
                    SetCode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    SetName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    CollectorNumber = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    ImageUri = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    MatchSpecificity = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Finish = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    MinCondition = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true, collation: "NOCASE"),
                    MaxPrice = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: true),
                    Priority = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    DesiredQuantity = table.Column<int>(type: "INTEGER", nullable: false),
                    FulfilledQuantity = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerBuyListItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerBuyListItems_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerBuyListItems_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerBuyListMatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: false),
                    LotId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    NameSnapshot = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                    SetCodeSnapshot = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    CollectorNumberSnapshot = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true, collation: "NOCASE"),
                    ConditionSnapshot = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    IsFoilSnapshot = table.Column<bool>(type: "INTEGER", nullable: false),
                    HoldStartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    HoldExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ExpiresSetByHand = table.Column<bool>(type: "INTEGER", nullable: false),
                    ContactedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastContactedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ContactCount = table.Column<int>(type: "INTEGER", nullable: false),
                    ContactNote = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    ResolvedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ResolvedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    ResolvedNote = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE"),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerBuyListMatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerBuyListMatches_CustomerBuyListItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "CustomerBuyListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBuyListItems_CustomerId",
                table: "CustomerBuyListItems",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBuyListItems_Game_Status",
                table: "CustomerBuyListItems",
                columns: new[] { "Game", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBuyListItems_SiteId",
                table: "CustomerBuyListItems",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBuyListMatches_CustomerId",
                table: "CustomerBuyListMatches",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBuyListMatches_ItemId",
                table: "CustomerBuyListMatches",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBuyListMatches_Status_LotId",
                table: "CustomerBuyListMatches",
                columns: new[] { "Status", "LotId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerBuyListMatches");

            migrationBuilder.DropTable(
                name: "CustomerBuyListItems");
        }
    }
}

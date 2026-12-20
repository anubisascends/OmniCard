using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    Game = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    SiteId = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    MatchName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    GameCardId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    SetCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    SetName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CollectorNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ImageUri = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    MatchSpecificity = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Finish = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    MinCondition = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    MaxPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Priority = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    DesiredQuantity = table.Column<int>(type: "int", nullable: false),
                    FulfilledQuantity = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ItemId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    LotId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    NameSnapshot = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SetCodeSnapshot = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    CollectorNumberSnapshot = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ConditionSnapshot = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    IsFoilSnapshot = table.Column<bool>(type: "bit", nullable: false),
                    HoldStartedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HoldExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiresSetByHand = table.Column<bool>(type: "bit", nullable: false),
                    ContactedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastContactedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ContactCount = table.Column<int>(type: "int", nullable: false),
                    ContactNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ResolvedNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OrderId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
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

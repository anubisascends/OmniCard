using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddCardNexusSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CardNexusSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SiteId = table.Column<int>(type: "int", nullable: true),
                    EncryptedApiKey = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    EncryptedWebhookSecret = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    PollingIntervalMinutes = table.Column<int>(type: "int", nullable: false),
                    SellerAccountId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SellerUsername = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SellerCurrency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    ShippingManagedByCardNexus = table.Column<bool>(type: "bit", nullable: false),
                    GrantedScopes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    LastTestedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastTestStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LastTestError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardNexusSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CardNexusSettings_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardNexusSettings_SiteId",
                table: "CardNexusSettings",
                column: "SiteId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CardNexusSettings");
        }
    }
}

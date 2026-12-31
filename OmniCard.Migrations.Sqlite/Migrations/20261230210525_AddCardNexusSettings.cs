using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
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
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: true),
                    EncryptedApiKey = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    EncryptedWebhookSecret = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    PollingIntervalMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    SellerAccountId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true, collation: "NOCASE"),
                    SellerUsername = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true, collation: "NOCASE"),
                    SellerCurrency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true, collation: "NOCASE"),
                    ShippingManagedByCardNexus = table.Column<bool>(type: "INTEGER", nullable: false),
                    GrantedScopes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true, collation: "NOCASE"),
                    LastTestedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastTestStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    LastTestError = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true, collation: "NOCASE")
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

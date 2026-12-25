using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddKioskCustomerAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AddedAtKiosk",
                table: "CustomerBuyListItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "CustomerNote",
                table: "CustomerBuyListItems",
                type: "TEXT",
                maxLength: 500,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.CreateTable(
                name: "CustomerKioskPins",
                columns: table => new
                {
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: false),
                    PinHash = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    FailedAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    LockedUntil = table.Column<DateTime>(type: "TEXT", nullable: true),
                    SetAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerKioskPins", x => x.CustomerId);
                    table.ForeignKey(
                        name: "FK_CustomerKioskPins_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerKioskPins");

            migrationBuilder.DropColumn(
                name: "AddedAtKiosk",
                table: "CustomerBuyListItems");

            migrationBuilder.DropColumn(
                name: "CustomerNote",
                table: "CustomerBuyListItems");
        }
    }
}

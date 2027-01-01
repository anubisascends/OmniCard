using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCardNexusFulfillment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Carrier",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 100,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "LabelDocumentKind",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 20,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<bool>(
                name: "LabelHasCustoms",
                table: "CardNexusOrders",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelRequestKey",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 64,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "LabelRequestMethodId",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 200,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "LabelRequestedAt",
                table: "CardNexusOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelService",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 200,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "LabelState",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 20,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<int>(
                name: "ShipAttempts",
                table: "CardNexusOrders",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ShipBatchId",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 64,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "ShipError",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 1000,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "ShipHandledAt",
                table: "CardNexusOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ShipNextAttemptAt",
                table: "CardNexusOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrackingNumber",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 100,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "TrackingStatus",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 100,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "TrackingUrl",
                table: "CardNexusOrders",
                type: "TEXT",
                maxLength: 2048,
                nullable: true,
                collation: "NOCASE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Carrier",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "LabelDocumentKind",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "LabelHasCustoms",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "LabelRequestKey",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "LabelRequestMethodId",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "LabelRequestedAt",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "LabelService",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "LabelState",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "ShipAttempts",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "ShipBatchId",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "ShipError",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "ShipHandledAt",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "ShipNextAttemptAt",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "TrackingNumber",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "TrackingStatus",
                table: "CardNexusOrders");

            migrationBuilder.DropColumn(
                name: "TrackingUrl",
                table: "CardNexusOrders");
        }
    }
}

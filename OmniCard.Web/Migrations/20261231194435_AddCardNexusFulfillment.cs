using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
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
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelDocumentKind",
                table: "CardNexusOrders",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LabelHasCustoms",
                table: "CardNexusOrders",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelRequestKey",
                table: "CardNexusOrders",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelRequestMethodId",
                table: "CardNexusOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LabelRequestedAt",
                table: "CardNexusOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelService",
                table: "CardNexusOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelState",
                table: "CardNexusOrders",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ShipAttempts",
                table: "CardNexusOrders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ShipBatchId",
                table: "CardNexusOrders",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShipError",
                table: "CardNexusOrders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ShipHandledAt",
                table: "CardNexusOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ShipNextAttemptAt",
                table: "CardNexusOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrackingNumber",
                table: "CardNexusOrders",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrackingStatus",
                table: "CardNexusOrders",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrackingUrl",
                table: "CardNexusOrders",
                type: "nvarchar(2048)",
                maxLength: 2048,
                nullable: true);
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

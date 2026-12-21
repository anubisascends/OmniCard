using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddShrinkageTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LocationId",
                table: "InventoryWriteOffs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationName",
                table: "InventoryWriteOffs",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LotSnapshot",
                table: "InventoryWriteOffs",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OccurredAt",
                table: "InventoryWriteOffs",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "RestoredLotId",
                table: "InventoryWriteOffs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Section",
                table: "InventoryWriteOffs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SetCode",
                table: "InventoryWriteOffs",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidReason",
                table: "InventoryWriteOffs",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VoidedAt",
                table: "InventoryWriteOffs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidedByName",
                table: "InventoryWriteOffs",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VoidedByUserId",
                table: "InventoryWriteOffs",
                type: "int",
                nullable: true);

            // Existing write-offs happened when they were recorded; they keep their product's set code where it still exists.
            migrationBuilder.Sql("UPDATE InventoryWriteOffs SET OccurredAt = CreatedAt");
            migrationBuilder.Sql("UPDATE InventoryWriteOffs SET SetCode = (SELECT LEFT(Products.SetCode, 64) FROM Products WHERE Products.Id = InventoryWriteOffs.ProductId)");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryWriteOffs_OccurredAt",
                table: "InventoryWriteOffs",
                column: "OccurredAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryWriteOffs_OccurredAt",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "LocationName",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "LotSnapshot",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "OccurredAt",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "RestoredLotId",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "Section",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "SetCode",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "VoidReason",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "VoidedAt",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "VoidedByName",
                table: "InventoryWriteOffs");

            migrationBuilder.DropColumn(
                name: "VoidedByUserId",
                table: "InventoryWriteOffs");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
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
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationName",
                table: "InventoryWriteOffs",
                type: "TEXT",
                maxLength: 200,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "LotSnapshot",
                table: "InventoryWriteOffs",
                type: "TEXT",
                nullable: true,
                collation: "NOCASE");

            // Added empty, filled below, then made required: SQLite can only give a new required column a default, which
            // the model doesn't have (the table is rebuilt so the schema matches a fresh one).
            migrationBuilder.AddColumn<DateTime>(
                name: "OccurredAt",
                table: "InventoryWriteOffs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RestoredLotId",
                table: "InventoryWriteOffs",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Section",
                table: "InventoryWriteOffs",
                type: "TEXT",
                maxLength: 100,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "SetCode",
                table: "InventoryWriteOffs",
                type: "TEXT",
                maxLength: 64,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "VoidReason",
                table: "InventoryWriteOffs",
                type: "TEXT",
                maxLength: 500,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<DateTime>(
                name: "VoidedAt",
                table: "InventoryWriteOffs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidedByName",
                table: "InventoryWriteOffs",
                type: "TEXT",
                maxLength: 256,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<int>(
                name: "VoidedByUserId",
                table: "InventoryWriteOffs",
                type: "INTEGER",
                nullable: true);

            // Existing write-offs happened when they were recorded; they keep their product's set code where it still exists.
            migrationBuilder.Sql("UPDATE InventoryWriteOffs SET OccurredAt = CreatedAt");
            migrationBuilder.Sql("UPDATE InventoryWriteOffs SET SetCode = (SELECT substr(Products.SetCode, 1, 64) FROM Products WHERE Products.Id = InventoryWriteOffs.ProductId)");

            migrationBuilder.AlterColumn<DateTime>(
                name: "OccurredAt",
                table: "InventoryWriteOffs",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "TEXT",
                oldNullable: true);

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

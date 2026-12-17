using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddTabPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CartRevision",
                table: "Orders",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ParkedAt",
                table: "Orders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PointsWanted",
                table: "Orders",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PointsRedeemed",
                table: "OrderPayments",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReversesPaymentId",
                table: "OrderPayments",
                type: "INTEGER",
                nullable: true);

            // The points put on an open cart were kept in PointsRedeemed; that now holds only points already spent.
            migrationBuilder.Sql("UPDATE Orders SET PointsWanted = PointsRedeemed, PointsRedeemed = 0 " +
                "WHERE Channel = 'Counter' AND Status = 'Created' AND CompletedAt IS NULL AND IsPreOrder = 0 AND StoreCreditApplied = 0 AND PointsRedeemed <> 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Orders SET PointsRedeemed = PointsWanted WHERE PointsWanted <> 0 AND PointsRedeemed = 0");

            migrationBuilder.DropColumn(
                name: "CartRevision",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ParkedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PointsWanted",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PointsRedeemed",
                table: "OrderPayments");

            migrationBuilder.DropColumn(
                name: "ReversesPaymentId",
                table: "OrderPayments");
        }
    }
}

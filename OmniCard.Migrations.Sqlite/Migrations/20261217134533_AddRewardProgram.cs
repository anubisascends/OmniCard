using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddRewardProgram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PointsRedeemed",
                table: "Orders",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "StoreCreditApplied",
                table: "Orders",
                type: "REAL",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<int>(
                name: "LifetimePointsEarned",
                table: "Customers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PointsBalance",
                table: "Customers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RewardLevelId",
                table: "Customers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RewardLevelLocked",
                table: "Customers",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "RewardDepartmentRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DepartmentId = table.Column<int>(type: "INTEGER", nullable: false),
                    DollarsPerPoint = table.Column<double>(type: "REAL", precision: 18, scale: 4, nullable: true),
                    IsEligible = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardDepartmentRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RewardDepartmentRules_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RewardLevels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "NOCASE"),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    BadgeColor = table.Column<string>(type: "TEXT", maxLength: 7, nullable: true, collation: "NOCASE"),
                    QualificationType = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    QualificationThreshold = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    QualificationDays = table.Column<int>(type: "INTEGER", nullable: true),
                    PointMultiplier = table.Column<double>(type: "REAL", precision: 9, scale: 4, nullable: false),
                    LevelUpBonusPoints = table.Column<int>(type: "INTEGER", nullable: false),
                    PerOrderBonusPoints = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardLevels", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RewardPointTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: false),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: true),
                    Type = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    PointsDelta = table.Column<int>(type: "INTEGER", nullable: false),
                    BalanceAfter = table.Column<int>(type: "INTEGER", nullable: false),
                    QualifyingSpend = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    RewardLevelId = table.Column<int>(type: "INTEGER", nullable: true),
                    Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false, collation: "NOCASE"),
                    Details = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardPointTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RewardPointTransactions_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_RewardLevelId",
                table: "Customers",
                column: "RewardLevelId");

            migrationBuilder.CreateIndex(
                name: "IX_RewardDepartmentRules_DepartmentId",
                table: "RewardDepartmentRules",
                column: "DepartmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RewardPointTransactions_CustomerId",
                table: "RewardPointTransactions",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_RewardPointTransactions_OrderId",
                table: "RewardPointTransactions",
                column: "OrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_Customers_RewardLevels_RewardLevelId",
                table: "Customers",
                column: "RewardLevelId",
                principalTable: "RewardLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Customers_RewardLevels_RewardLevelId",
                table: "Customers");

            migrationBuilder.DropTable(
                name: "RewardDepartmentRules");

            migrationBuilder.DropTable(
                name: "RewardLevels");

            migrationBuilder.DropTable(
                name: "RewardPointTransactions");

            migrationBuilder.DropIndex(
                name: "IX_Customers_RewardLevelId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "PointsRedeemed",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "StoreCreditApplied",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "LifetimePointsEarned",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "PointsBalance",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "RewardLevelId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "RewardLevelLocked",
                table: "Customers");
        }
    }
}

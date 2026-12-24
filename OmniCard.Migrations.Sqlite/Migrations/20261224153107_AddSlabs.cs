using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddSlabs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SlabSnapshot",
                table: "OrderLines",
                type: "TEXT",
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "AutographGrade",
                table: "Lots",
                type: "TEXT",
                maxLength: 20,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "CertNumber",
                table: "Lots",
                type: "TEXT",
                maxLength: 32,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "Grade",
                table: "Lots",
                type: "TEXT",
                maxLength: 16,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "GradeDescription",
                table: "Lots",
                type: "TEXT",
                maxLength: 100,
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<double>(
                name: "GradeValue",
                table: "Lots",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GradingCompany",
                table: "Lots",
                type: "TEXT",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PopulationHigher",
                table: "Lots",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SlabMetadataJson",
                table: "Lots",
                type: "TEXT",
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.AddColumn<int>(
                name: "SlabSpecId",
                table: "Lots",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SlabVerifiedAt",
                table: "Lots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TotalPopulation",
                table: "Lots",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SlabCertCaches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Company = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CertNumber = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, collation: "NOCASE"),
                    Found = table.Column<bool>(type: "INTEGER", nullable: false),
                    ResultJson = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    FetchedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlabCertCaches", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Lots_CertNumber",
                table: "Lots",
                column: "CertNumber",
                filter: "CertNumber IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SlabCertCaches_Company_CertNumber",
                table: "SlabCertCaches",
                columns: new[] { "Company", "CertNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SlabCertCaches");

            migrationBuilder.DropIndex(
                name: "IX_Lots_CertNumber",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "SlabSnapshot",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "AutographGrade",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "CertNumber",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "Grade",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "GradeDescription",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "GradeValue",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "GradingCompany",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "PopulationHigher",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "SlabMetadataJson",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "SlabSpecId",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "SlabVerifiedAt",
                table: "Lots");

            migrationBuilder.DropColumn(
                name: "TotalPopulation",
                table: "Lots");
        }
    }
}

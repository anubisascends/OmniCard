using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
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
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AutographGrade",
                table: "Lots",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CertNumber",
                table: "Lots",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Grade",
                table: "Lots",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GradeDescription",
                table: "Lots",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "GradeValue",
                table: "Lots",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GradingCompany",
                table: "Lots",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PopulationHigher",
                table: "Lots",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SlabMetadataJson",
                table: "Lots",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SlabSpecId",
                table: "Lots",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SlabVerifiedAt",
                table: "Lots",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TotalPopulation",
                table: "Lots",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SlabCertCaches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Company = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CertNumber = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Found = table.Column<bool>(type: "bit", nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FetchedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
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

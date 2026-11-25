using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPilot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddSearchProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SearchProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    MinimumSalary = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: true),
                    MaximumSalary = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: true),
                    SalaryCurrency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false, defaultValue: "MYR"),
                    SalaryPeriod = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    HighestEducation = table.Column<int>(type: "INTEGER", nullable: true),
                    FieldOfStudy = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    YearsOfExperience = table.Column<decimal>(type: "TEXT", precision: 4, scale: 1, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SearchProfiles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SearchEmploymentTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SearchProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchEmploymentTypes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SearchEmploymentTypes_SearchProfiles_SearchProfileId",
                        column: x => x.SearchProfileId,
                        principalTable: "SearchProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SearchKeywords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SearchProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Keyword = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchKeywords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SearchKeywords_SearchProfiles_SearchProfileId",
                        column: x => x.SearchProfileId,
                        principalTable: "SearchProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SearchLocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SearchProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CountryCode = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false),
                    State = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    City = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SearchLocations_SearchProfiles_SearchProfileId",
                        column: x => x.SearchProfileId,
                        principalTable: "SearchProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SearchSkills",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SearchProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SkillName = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchSkills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SearchSkills_SearchProfiles_SearchProfileId",
                        column: x => x.SearchProfileId,
                        principalTable: "SearchProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SearchWorkArrangements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SearchProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchWorkArrangements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SearchWorkArrangements_SearchProfiles_SearchProfileId",
                        column: x => x.SearchProfileId,
                        principalTable: "SearchProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SearchEmploymentTypes_SearchProfileId_Type",
                table: "SearchEmploymentTypes",
                columns: new[] { "SearchProfileId", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SearchKeywords_SearchProfileId_Keyword_Type",
                table: "SearchKeywords",
                columns: new[] { "SearchProfileId", "Keyword", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SearchLocations_SearchProfileId",
                table: "SearchLocations",
                column: "SearchProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_SearchProfiles_UserId",
                table: "SearchProfiles",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SearchSkills_SearchProfileId_SkillName",
                table: "SearchSkills",
                columns: new[] { "SearchProfileId", "SkillName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SearchWorkArrangements_SearchProfileId_Type",
                table: "SearchWorkArrangements",
                columns: new[] { "SearchProfileId", "Type" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SearchEmploymentTypes");

            migrationBuilder.DropTable(
                name: "SearchKeywords");

            migrationBuilder.DropTable(
                name: "SearchLocations");

            migrationBuilder.DropTable(
                name: "SearchSkills");

            migrationBuilder.DropTable(
                name: "SearchWorkArrangements");

            migrationBuilder.DropTable(
                name: "SearchProfiles");
        }
    }
}

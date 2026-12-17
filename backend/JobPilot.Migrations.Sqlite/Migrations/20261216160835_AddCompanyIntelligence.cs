using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPilot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyIntelligence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Companies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IdentityKey = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Companies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CompanyResearchReports",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Limited = table.Column<bool>(type: "INTEGER", nullable: false),
                    Content = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyResearchReports", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_CompanyResearchReports_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompanyResearchRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CompanyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Initiator = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    Failure = table.Column<string>(type: "TEXT", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Searches = table.Column<int>(type: "INTEGER", nullable: false),
                    Fetches = table.Column<int>(type: "INTEGER", nullable: false),
                    Analyses = table.Column<int>(type: "INTEGER", nullable: false),
                    InputTokens = table.Column<int>(type: "INTEGER", nullable: true),
                    OutputTokens = table.Column<int>(type: "INTEGER", nullable: true),
                    EstimatedUsd = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyResearchRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompanyResearchRuns_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "JobCompanies",
                columns: table => new
                {
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CompanyId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobCompanies", x => x.JobId);
                    table.ForeignKey(
                        name: "FK_JobCompanies_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_JobCompanies_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompanyResearchSources",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EvidenceId = table.Column<string>(type: "TEXT", nullable: false),
                    Metadata = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyResearchSources", x => new { x.CompanyId, x.EvidenceId });
                    table.ForeignKey(
                        name: "FK_CompanyResearchSources_CompanyResearchReports_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "CompanyResearchReports",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Companies_IdentityKey",
                table: "Companies",
                column: "IdentityKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CompanyResearchRuns_CompanyId",
                table: "CompanyResearchRuns",
                column: "CompanyId",
                unique: true,
                filter: "\"FinishedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_JobCompanies_CompanyId",
                table: "JobCompanies",
                column: "CompanyId");

            // Never conflate unresolved trading names across jobs.
            const string identities = """
                WITH identities AS (
                    SELECT "Id", trim("CompanyName") AS employer,
                        CASE WHEN upper(trim("CompanyName")) LIKE '% BHD'
                               OR upper(trim("CompanyName")) LIKE '% BHD.'
                               OR upper(trim("CompanyName")) LIKE '% BERHAD'
                            THEN 'legal:' || trim("CompanyName")
                            WHEN (upper(trim("CompanyName")) LIKE '% SDN. BHD. (_%)'
                                  OR upper(trim("CompanyName")) LIKE '% SDN BHD (_%)')
                                AND trim("Location") <> ''
                                AND "Location" NOT LIKE '%|%' AND "CompanyName" NOT LIKE '%|%'
                                AND NOT EXISTS (
                                    SELECT 1 FROM "JobSourceListings" l WHERE l."JobId" = "Jobs"."Id"
                                    AND (trim(l."OriginalCompanyName") <> trim("Jobs"."CompanyName")
                                        OR trim(l."OriginalLocation") <> trim("Jobs"."Location")))
                            THEN 'trade:' || trim("CompanyName") || '|' || trim("Location")
                            ELSE 'job:' || lower(CAST("Id" AS TEXT)) END AS identity_key
                    FROM "Jobs"
                )
                """;
            migrationBuilder.Sql(identities + """

                INSERT INTO "Companies" ("Id", "Name", "IdentityKey")
                SELECT "Id", employer, identity_key FROM (
                    SELECT *, row_number() OVER (PARTITION BY identity_key ORDER BY "Id") AS position_no
                    FROM identities
                ) ranked WHERE position_no = 1
                """);
            migrationBuilder.Sql(identities + """

                INSERT INTO "JobCompanies" ("JobId", "CompanyId")
                SELECT i."Id", c."Id" FROM identities i JOIN "Companies" c ON c."IdentityKey" = i.identity_key
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompanyResearchRuns");

            migrationBuilder.DropTable(
                name: "CompanyResearchSources");

            migrationBuilder.DropTable(
                name: "JobCompanies");

            migrationBuilder.DropTable(
                name: "CompanyResearchReports");

            migrationBuilder.DropTable(
                name: "Companies");
        }
    }
}

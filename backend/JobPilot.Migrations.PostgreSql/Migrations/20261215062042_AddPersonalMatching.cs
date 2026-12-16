using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPilot.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class AddPersonalMatching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MatchingRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ProfileFingerprint = table.Column<string>(type: "text", nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "text", nullable: false),
                    CandidateCount = table.Column<int>(type: "integer", nullable: false),
                    AnalysedCount = table.Column<int>(type: "integer", nullable: false),
                    RecommendedCount = table.Column<int>(type: "integer", nullable: false),
                    CacheHitCount = table.Column<int>(type: "integer", nullable: false),
                    AttemptsJson = table.Column<string>(type: "text", nullable: false),
                    LastAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ErrorSummary = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchingRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchingRuns_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "JobMatchResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    FinalScore = table.Column<double>(type: "double precision", nullable: true),
                    RankingScore = table.Column<double>(type: "double precision", nullable: true),
                    EvidenceCoverage = table.Column<double>(type: "double precision", nullable: false),
                    ScoreBreakdownJson = table.Column<string>(type: "text", nullable: false),
                    AnalysisJson = table.Column<string>(type: "text", nullable: true),
                    ProfileFingerprint = table.Column<string>(type: "text", nullable: false),
                    JobFingerprint = table.Column<string>(type: "text", nullable: false),
                    SemanticFingerprint = table.Column<string>(type: "text", nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "text", nullable: false),
                    EvaluatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobMatchResults", x => x.Id);
                    table.CheckConstraint("CK_Match_Ranges", "\"FinalScore\" BETWEEN 0 AND 100 AND \"RankingScore\" BETWEEN 0 AND 100 AND \"EvidenceCoverage\" BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_JobMatchResults_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_JobMatchResults_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_JobMatchResults_MatchingRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "MatchingRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobMatchResults_JobId",
                table: "JobMatchResults",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_JobMatchResults_RunId",
                table: "JobMatchResults",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_JobMatchResults_UserId_JobId",
                table: "JobMatchResults",
                columns: new[] { "UserId", "JobId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobMatchResults_UserId_RankingScore",
                table: "JobMatchResults",
                columns: new[] { "UserId", "RankingScore" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchingRuns_LastAttemptAt",
                table: "MatchingRuns",
                column: "LastAttemptAt");

            migrationBuilder.CreateIndex(
                name: "IX_MatchingRuns_UserId",
                table: "MatchingRuns",
                column: "UserId",
                unique: true,
                filter: "\"CompletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MatchingRuns_UserId_RequestedAt",
                table: "MatchingRuns",
                columns: new[] { "UserId", "RequestedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JobMatchResults");

            migrationBuilder.DropTable(
                name: "MatchingRuns");
        }
    }
}

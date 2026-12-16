using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPilot.Migrations.Sqlite.Migrations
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
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<string>(type: "TEXT", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ProfileFingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "TEXT", nullable: false),
                    CandidateCount = table.Column<int>(type: "INTEGER", nullable: false),
                    AnalysedCount = table.Column<int>(type: "INTEGER", nullable: false),
                    RecommendedCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CacheHitCount = table.Column<int>(type: "INTEGER", nullable: false),
                    AttemptsJson = table.Column<string>(type: "TEXT", nullable: false),
                    LastAttemptAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ErrorSummary = table.Column<string>(type: "TEXT", nullable: true)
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
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FinalScore = table.Column<double>(type: "REAL", nullable: true),
                    RankingScore = table.Column<double>(type: "REAL", nullable: true),
                    EvidenceCoverage = table.Column<double>(type: "REAL", nullable: false),
                    ScoreBreakdownJson = table.Column<string>(type: "TEXT", nullable: false),
                    AnalysisJson = table.Column<string>(type: "TEXT", nullable: true),
                    ProfileFingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    JobFingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    SemanticFingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "TEXT", nullable: false),
                    EvaluatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false)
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

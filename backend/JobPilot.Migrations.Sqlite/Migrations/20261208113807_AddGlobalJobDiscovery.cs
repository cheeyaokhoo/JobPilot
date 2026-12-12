using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace JobPilot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddGlobalJobDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    NormalizedTitle = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    CompanyName = table.Column<string>(type: "TEXT", maxLength: 240, nullable: false),
                    NormalizedCompanyName = table.Column<string>(type: "TEXT", maxLength: 240, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 50000, nullable: true),
                    NormalizedDescription = table.Column<string>(type: "TEXT", maxLength: 50000, nullable: true),
                    Location = table.Column<string>(type: "TEXT", maxLength: 240, nullable: true),
                    NormalizedLocation = table.Column<string>(type: "TEXT", maxLength: 240, nullable: true),
                    EmploymentType = table.Column<int>(type: "INTEGER", nullable: true),
                    WorkArrangement = table.Column<int>(type: "INTEGER", nullable: true),
                    SalaryMin = table.Column<decimal>(type: "TEXT", precision: 14, scale: 2, nullable: true),
                    SalaryMax = table.Column<decimal>(type: "TEXT", precision: 14, scale: 2, nullable: true),
                    SalaryCurrency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true),
                    SalaryPeriod = table.Column<int>(type: "INTEGER", nullable: true),
                    ExperienceLevel = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Category = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    FirstDiscoveredAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastSeenAt = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Jobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "JobSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Code = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    BaseUrl = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobSources", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DiscoveryRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    JobSourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    CompletedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    JobsDiscovered = table.Column<int>(type: "INTEGER", nullable: false),
                    JobsCreated = table.Column<int>(type: "INTEGER", nullable: false),
                    JobsUpdated = table.Column<int>(type: "INTEGER", nullable: false),
                    DuplicatesDetected = table.Column<int>(type: "INTEGER", nullable: false),
                    JobsSkipped = table.Column<int>(type: "INTEGER", nullable: false),
                    ErrorCount = table.Column<int>(type: "INTEGER", nullable: false),
                    ErrorSummary = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscoveryRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscoveryRuns_JobSources_JobSourceId",
                        column: x => x.JobSourceId,
                        principalTable: "JobSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobSourceListings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false),
                    JobSourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalJobId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    OriginalUrl = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    CanonicalUrl = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    OriginalTitle = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    OriginalCompanyName = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    OriginalLocation = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    OriginalDescription = table.Column<string>(type: "TEXT", maxLength: 50000, nullable: true),
                    SourcePublishedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    FirstSeenAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastSeenAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastUpdatedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    SourceStatus = table.Column<int>(type: "INTEGER", nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobSourceListings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JobSourceListings_JobSources_JobSourceId",
                        column: x => x.JobSourceId,
                        principalTable: "JobSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobSourceListings_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "BaseUrl", "Code", "CreatedAt", "IsEnabled", "Name", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893001"), "https://my.jobstreet.com", "jobstreet", 639322848000000000L, false, "JobStreet", 639322848000000000L },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893002"), "https://www.ricebowl.my", "ricebowl", 639322848000000000L, false, "Ricebowl", 639322848000000000L },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893003"), "https://www.maukerja.my", "maukerja", 639322848000000000L, false, "MauKerja", 639322848000000000L },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893004"), "https://my.hiredly.com", "hiredly", 639322848000000000L, false, "Hiredly", 639322848000000000L }
                });

            migrationBuilder.CreateIndex(
                name: "IX_DiscoveryRuns_JobSourceId_StartedAt",
                table: "DiscoveryRuns",
                columns: new[] { "JobSourceId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_NormalizedIdentity",
                table: "Jobs",
                columns: new[] { "NormalizedTitle", "NormalizedCompanyName", "NormalizedLocation" });

            migrationBuilder.CreateIndex(
                name: "IX_JobSourceListings_JobId",
                table: "JobSourceListings",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_JobSourceListings_JobSourceId_CanonicalUrl",
                table: "JobSourceListings",
                columns: new[] { "JobSourceId", "CanonicalUrl" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobSourceListings_JobSourceId_ExternalJobId",
                table: "JobSourceListings",
                columns: new[] { "JobSourceId", "ExternalJobId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobSources_Code",
                table: "JobSources",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DiscoveryRuns");

            migrationBuilder.DropTable(
                name: "JobSourceListings");

            migrationBuilder.DropTable(
                name: "JobSources");

            migrationBuilder.DropTable(
                name: "Jobs");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace JobPilot.Migrations.PostgreSql.Migrations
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
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    NormalizedTitle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CompanyName = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    NormalizedCompanyName = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    Description = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: true),
                    NormalizedDescription = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: true),
                    Location = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    NormalizedLocation = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    EmploymentType = table.Column<int>(type: "integer", nullable: true),
                    WorkArrangement = table.Column<int>(type: "integer", nullable: true),
                    SalaryMin = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    SalaryMax = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    SalaryCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    SalaryPeriod = table.Column<int>(type: "integer", nullable: true),
                    ExperienceLevel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Category = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    FirstDiscoveredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Jobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "JobSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    BaseUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobSources", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DiscoveryRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JobSourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    JobsDiscovered = table.Column<int>(type: "integer", nullable: false),
                    JobsCreated = table.Column<int>(type: "integer", nullable: false),
                    JobsUpdated = table.Column<int>(type: "integer", nullable: false),
                    DuplicatesDetected = table.Column<int>(type: "integer", nullable: false),
                    JobsSkipped = table.Column<int>(type: "integer", nullable: false),
                    ErrorCount = table.Column<int>(type: "integer", nullable: false),
                    ErrorSummary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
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
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobSourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalJobId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    OriginalUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CanonicalUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    OriginalTitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    OriginalCompanyName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    OriginalLocation = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    OriginalDescription = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: true),
                    SourcePublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FirstSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastUpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SourceStatus = table.Column<int>(type: "integer", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893001"), "https://my.jobstreet.com", "jobstreet", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "JobStreet", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893002"), "https://www.ricebowl.my", "ricebowl", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "Ricebowl", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893003"), "https://www.maukerja.my", "maukerja", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "MauKerja", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893004"), "https://my.hiredly.com", "hiredly", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "Hiredly", new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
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

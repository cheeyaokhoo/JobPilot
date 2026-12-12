using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace JobPilot.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class AddGoogleJobsDiscoveryAndEnrichment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DetailContentHash",
                table: "JobSourceListings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DetailEnrichedAt",
                table: "JobSourceListings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscoveryChannel",
                table: "JobSourceListings",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscoveryChannelJobId",
                table: "JobSourceListings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalSalaryText",
                table: "JobSourceListings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourcePostedText",
                table: "JobSourceListings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "BaseUrl", "Code", "CreatedAt", "IsEnabled", "Name", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893005"), "https://malaysia.indeed.com", "indeed", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "Indeed", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893006"), "https://www.google.com", "other", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "Other source", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893007"), "https://serpapi.com", "google_jobs", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "Google Jobs (SerpApi)", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobSourceListings_DiscoveryChannel_DiscoveryChannelJobId",
                table: "JobSourceListings",
                columns: new[] { "DiscoveryChannel", "DiscoveryChannelJobId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JobSourceListings_DiscoveryChannel_DiscoveryChannelJobId",
                table: "JobSourceListings");

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893005"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893006"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893007"));

            migrationBuilder.DropColumn(
                name: "DetailContentHash",
                table: "JobSourceListings");

            migrationBuilder.DropColumn(
                name: "DetailEnrichedAt",
                table: "JobSourceListings");

            migrationBuilder.DropColumn(
                name: "DiscoveryChannel",
                table: "JobSourceListings");

            migrationBuilder.DropColumn(
                name: "DiscoveryChannelJobId",
                table: "JobSourceListings");

            migrationBuilder.DropColumn(
                name: "OriginalSalaryText",
                table: "JobSourceListings");

            migrationBuilder.DropColumn(
                name: "SourcePostedText",
                table: "JobSourceListings");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace JobPilot.Migrations.Sqlite.Migrations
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
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DetailEnrichedAt",
                table: "JobSourceListings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscoveryChannel",
                table: "JobSourceListings",
                type: "TEXT",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscoveryChannelJobId",
                table: "JobSourceListings",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalSalaryText",
                table: "JobSourceListings",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourcePostedText",
                table: "JobSourceListings",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "BaseUrl", "Code", "CreatedAt", "IsEnabled", "Name", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893005"), "https://malaysia.indeed.com", "indeed", 639326304000000000L, false, "Indeed", 639326304000000000L },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893006"), "https://www.google.com", "other", 639326304000000000L, false, "Other source", 639326304000000000L },
                    { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893007"), "https://serpapi.com", "google_jobs", 639326304000000000L, false, "Google Jobs (SerpApi)", 639326304000000000L }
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

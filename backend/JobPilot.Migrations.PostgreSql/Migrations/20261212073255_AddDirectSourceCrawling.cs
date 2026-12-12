using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPilot.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectSourceCrawling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExcludedLinkCount",
                table: "DiscoveryRuns",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IncrementalSkipCount",
                table: "DiscoveryRuns",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequestCount",
                table: "DiscoveryRuns",
                type: "integer",
                nullable: true);

            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "BaseUrl", "Code", "CreatedAt", "IsEnabled", "Name", "UpdatedAt" },
                values: new object[] { new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893008"), "https://candidates.myfuturejobs.gov.my", "myfuturejobs", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, "MYFutureJobs", new DateTimeOffset(new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("f17073f6-41fa-4f7e-8fc0-0e10eb893008"));

            migrationBuilder.DropColumn(
                name: "ExcludedLinkCount",
                table: "DiscoveryRuns");

            migrationBuilder.DropColumn(
                name: "IncrementalSkipCount",
                table: "DiscoveryRuns");

            migrationBuilder.DropColumn(
                name: "RequestCount",
                table: "DiscoveryRuns");
        }
    }
}

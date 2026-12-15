using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPilot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddListingLifecycleEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "LastVerifiedAt",
                table: "JobSourceListings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SourceExpiresAt",
                table: "JobSourceListings",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastVerifiedAt",
                table: "JobSourceListings");

            migrationBuilder.DropColumn(
                name: "SourceExpiresAt",
                table: "JobSourceListings");
        }
    }
}

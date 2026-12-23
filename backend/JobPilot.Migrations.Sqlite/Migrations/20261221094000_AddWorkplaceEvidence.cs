using Microsoft.EntityFrameworkCore.Migrations;

namespace JobPilot.Migrations.Sqlite.Migrations;

public partial class AddWorkplaceEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("WorkplaceEvidenceJson", "JobSourceListings", type: "TEXT", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("WorkplaceEvidenceJson", "JobSourceListings");
}

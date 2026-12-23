using Microsoft.EntityFrameworkCore.Migrations;

namespace JobPilot.Migrations.PostgreSql.Migrations;

public partial class AddWorkplaceEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("WorkplaceEvidenceJson", "JobSourceListings", type: "text", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("WorkplaceEvidenceJson", "JobSourceListings");
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace server.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261218131316_IndependentPanelRatings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SecondaryPanelId",
            table: "Openings",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ActorId",
            table: "Events",
            type: "nvarchar(450)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(max)");

        migrationBuilder.CreateIndex(
            name: "IX_Events_CaseId_ActorId",
            table: "Events",
            columns: new[] { "CaseId", "ActorId" },
            unique: true,
            filter: "[Action] = 'panel-rating'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Events_CaseId_ActorId",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "SecondaryPanelId",
            table: "Openings");

        migrationBuilder.AlterColumn<string>(
            name: "ActorId",
            table: "Events",
            type: "nvarchar(max)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(450)");
    }
}

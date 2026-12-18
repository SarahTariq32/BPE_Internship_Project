using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace server.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261218131011_ToBeAutomation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ProposedAt",
            table: "Slots",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ReminderKey",
            table: "Messages",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "DegreeRulePassed",
            table: "Cases",
            type: "bit",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "EligibilityCheckedAt",
            table: "Cases",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "SemesterRulePassed",
            table: "Cases",
            type: "bit",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Messages_CaseId_RecipientId_ReminderKey",
            table: "Messages",
            columns: new[] { "CaseId", "RecipientId", "ReminderKey" },
            unique: true,
            filter: "[ReminderKey] IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Messages_CaseId_RecipientId_ReminderKey",
            table: "Messages");

        migrationBuilder.DropColumn(
            name: "ProposedAt",
            table: "Slots");

        migrationBuilder.DropColumn(
            name: "ReminderKey",
            table: "Messages");

        migrationBuilder.DropColumn(
            name: "DegreeRulePassed",
            table: "Cases");

        migrationBuilder.DropColumn(
            name: "EligibilityCheckedAt",
            table: "Cases");

        migrationBuilder.DropColumn(
            name: "SemesterRulePassed",
            table: "Cases");
    }
}

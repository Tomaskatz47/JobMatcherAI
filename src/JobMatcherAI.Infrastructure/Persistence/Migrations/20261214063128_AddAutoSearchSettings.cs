using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobMatcherAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAutoSearchSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoSearchEnabled",
                table: "CandidateProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "AutoSearchIntervalHours",
                table: "CandidateProfiles",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastAutoSearchAt",
                table: "CandidateProfiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int[]>(
                name: "PreferredPortals",
                table: "CandidateProfiles",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutoSearchEnabled",
                table: "CandidateProfiles");

            migrationBuilder.DropColumn(
                name: "AutoSearchIntervalHours",
                table: "CandidateProfiles");

            migrationBuilder.DropColumn(
                name: "LastAutoSearchAt",
                table: "CandidateProfiles");

            migrationBuilder.DropColumn(
                name: "PreferredPortals",
                table: "CandidateProfiles");
        }
    }
}

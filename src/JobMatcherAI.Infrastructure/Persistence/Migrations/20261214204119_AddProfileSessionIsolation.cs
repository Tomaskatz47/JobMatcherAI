using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobMatcherAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileSessionIsolation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastAccessedAt",
                table: "CandidateProfiles",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "NOW()");

            migrationBuilder.AddColumn<Guid>(
                name: "SessionId",
                table: "CandidateProfiles",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateProfiles_SessionId",
                table: "CandidateProfiles",
                column: "SessionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CandidateProfiles_SessionId",
                table: "CandidateProfiles");

            migrationBuilder.DropColumn(
                name: "LastAccessedAt",
                table: "CandidateProfiles");

            migrationBuilder.DropColumn(
                name: "SessionId",
                table: "CandidateProfiles");
        }
    }
}

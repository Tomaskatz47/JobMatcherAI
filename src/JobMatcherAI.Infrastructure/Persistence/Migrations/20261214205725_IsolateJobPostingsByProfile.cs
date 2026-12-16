using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobMatcherAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IsolateJobPostingsByProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Limpia vacantes huérfanas previas al aislamiento por perfil antes de crear la FK NOT NULL
            migrationBuilder.Sql("DELETE FROM \"JobMatchEvaluations\"; DELETE FROM \"JobPostings\";");

            migrationBuilder.DropIndex(
                name: "IX_JobPostings_ContentHash",
                table: "JobPostings");

            migrationBuilder.AddColumn<Guid>(
                name: "CandidateProfileId",
                table: "JobPostings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_CandidateProfileId_ContentHash",
                table: "JobPostings",
                columns: new[] { "CandidateProfileId", "ContentHash" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_JobPostings_CandidateProfiles_CandidateProfileId",
                table: "JobPostings",
                column: "CandidateProfileId",
                principalTable: "CandidateProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobPostings_CandidateProfiles_CandidateProfileId",
                table: "JobPostings");

            migrationBuilder.DropIndex(
                name: "IX_JobPostings_CandidateProfileId_ContentHash",
                table: "JobPostings");

            migrationBuilder.DropColumn(
                name: "CandidateProfileId",
                table: "JobPostings");

            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_ContentHash",
                table: "JobPostings",
                column: "ContentHash",
                unique: true);
        }
    }
}

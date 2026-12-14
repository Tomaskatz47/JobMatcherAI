using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobMatcherAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobCountryColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "JobPostings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Country",
                table: "JobPostings");
        }
    }
}

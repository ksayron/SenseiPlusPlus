using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CodeCheckReassessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_code_quiz_contributions_owner_id_stage_fingerprint_concept_~",
                schema: "evidence",
                table: "code_quiz_contributions");

            migrationBuilder.AddColumn<bool>(
                name: "is_current",
                schema: "evidence",
                table: "code_quiz_contributions",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_code_quiz_contributions_owner_id_stage_fingerprint_concept_~",
                schema: "evidence",
                table: "code_quiz_contributions",
                columns: new[] { "owner_id", "stage_fingerprint", "concept_id" },
                unique: true,
                filter: "is_current");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_code_quiz_contributions_owner_id_stage_fingerprint_concept_~",
                schema: "evidence",
                table: "code_quiz_contributions");

            migrationBuilder.DropColumn(
                name: "is_current",
                schema: "evidence",
                table: "code_quiz_contributions");

            migrationBuilder.CreateIndex(
                name: "IX_code_quiz_contributions_owner_id_stage_fingerprint_concept_~",
                schema: "evidence",
                table: "code_quiz_contributions",
                columns: new[] { "owner_id", "stage_fingerprint", "concept_id" },
                unique: true);
        }
    }
}

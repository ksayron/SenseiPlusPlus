using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PracticeEvidenceTimeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_practice_evidence_owner_id_received_at_id",
                schema: "learning",
                table: "practice_evidence",
                columns: new[] { "owner_id", "received_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_practice_evidence_owner_id_received_at_id",
                schema: "learning",
                table: "practice_evidence");
        }
    }
}

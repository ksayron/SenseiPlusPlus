using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RetireWorkJournals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Earlier installations can also contain context snapshots and their
            // circular revision/confirmation references inside work_reflection.
            // Keep deletion bounded to the two retired module schemas.
            migrationBuilder.Sql("""
                DELETE FROM evidence.knowledge_contributions
                WHERE observation_id IN (
                    SELECT id FROM evidence.observations
                    WHERE source_kind IN ('WorkEpisode', 'ApprovedExperienceRevision'));
                DELETE FROM evidence.status_revisions
                WHERE observation_id IN (
                    SELECT id FROM evidence.observations
                    WHERE source_kind IN ('WorkEpisode', 'ApprovedExperienceRevision'));
                DELETE FROM evidence.observations
                WHERE source_kind IN ('WorkEpisode', 'ApprovedExperienceRevision');
                DROP SCHEMA IF EXISTS experience CASCADE;
                DROP SCHEMA IF EXISTS work_reflection CASCADE;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Deleted journal records cannot be restored by a migration. Restore a database backup instead.");
        }
    }
}

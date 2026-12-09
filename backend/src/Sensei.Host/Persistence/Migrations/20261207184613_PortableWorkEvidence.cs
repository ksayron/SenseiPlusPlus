using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PortableWorkEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SendingConfirmedAt",
                schema: "organizations",
                table: "work_reports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreparationJson",
                schema: "evidence",
                table: "private_knowledge_reports",
                type: "text",
                nullable: false,
                defaultValue: "");

            // Existing rows reached this table only through validated server staging. Reconstruct
            // only their recorded snapshot, with unknown historical policy version marked legacy.
            // Own-project imports have no authorization and are intentionally excluded.
            migrationBuilder.Sql("""
                UPDATE evidence.private_knowledge_reports r
                SET "PreparationJson" = jsonb_build_object(
                    'authorizationId', r."AuthorizationId", 'preparedAt', r."CreatedAt",
                    'policyVersion', NULL, 'legacy', TRUE,
                    'snapshot', jsonb_build_object(
                        'id', r."Payload"::jsonb->'snapshotId',
                        'reviewId', r."Payload"::jsonb->'reviewId',
                        'modelRecipient', a."ModelRecipient", 'expiresAt', a."ExpiresAt",
                        'concepts', (SELECT jsonb_agg(jsonb_build_object(
                            'conceptId', c->'conceptId', 'value', c->'previousValue', 'version', c->'baseVersion'))
                            FROM jsonb_array_elements(r."Payload"::jsonb->'concepts') c)))::text
                FROM identity.knowledge_review_authorizations a
                WHERE r."AuthorizationId" = a."Id" AND r."PersonalId" = a."PersonalId"
                    AND r."State" = 'Pending' AND r."Payload" <> '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM evidence.private_knowledge_reports WHERE "PreparationJson" <> '')
                       OR EXISTS (SELECT 1 FROM organizations.work_reports WHERE "SendingConfirmedAt" IS NOT NULL)
                    THEN RAISE EXCEPTION 'downgrade_would_erase_portable_preparation_or_confirmation'; END IF;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "SendingConfirmedAt",
                schema: "organizations",
                table: "work_reports");

            migrationBuilder.DropColumn(
                name: "PreparationJson",
                schema: "evidence",
                table: "private_knowledge_reports");
        }
    }
}

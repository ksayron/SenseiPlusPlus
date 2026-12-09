using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RetainedWorkReportReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Offline rollout: stop old hosts/workers before migrating. These locks and the
            // migration transaction serialize extraction with any cleanup already in flight.
            migrationBuilder.Sql("LOCK TABLE organizations.work_reports, organizations.work_report_details IN ACCESS EXCLUSIVE MODE;");
            migrationBuilder.AddColumn<string>(
                name: "Review",
                schema: "organizations",
                table: "work_reports",
                type: "jsonb",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE organizations.work_reports AS r
                  SET "Review" = NULLIF(d."Payload" -> 'review', 'null'::jsonb)
                  FROM organizations.work_report_details AS d
                  WHERE d."ReportId" = r."Id" AND jsonb_typeof(d."Payload") = 'object';
                UPDATE organizations.work_report_details
                  SET "Payload" = "Payload" - 'review'
                  WHERE jsonb_typeof("Payload") = 'object';
                """);

            // The existing internal identity-deletion path must be as final as offboarding.
            // Keep its historical link teardown and retain a tombstone even without a profile.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION identity.end_deleted_work_link() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF OLD.account_type = 'Work' THEN
                    IF EXISTS (SELECT 1 FROM organizations.managers WHERE owner_id = OLD.id) THEN
                      RAISE EXCEPTION 'transfer_management_first' USING ERRCODE = '23514';
                    END IF;
                    INSERT INTO identity.work_offboarding ("OwnerId", "OrganizationId", "PerformedBy", "EndedAt")
                      VALUES (OLD.id, OLD.organization_id, OLD.id, now()) ON CONFLICT ("OwnerId") DO NOTHING;
                    UPDATE identity.login_accounts SET "SecurityStamp" = gen_random_uuid()::text WHERE "Id" = OLD.id;
                    UPDATE public."OpenIddictAuthorizations" SET "Status" = 'revoked' WHERE "Subject" = OLD.id::text;
                    -- Credentials cascade from the profile; native grant FKs otherwise restrict it.
                    DELETE FROM identity.cli_grants WHERE "OwnerId" = OLD.id;
                    DELETE FROM identity.mobile_grants WHERE "OwnerId" = OLD.id;
                    -- Direct project/repository assignments are active access, not report history.
                    DELETE FROM organizations.project_members WHERE owner_id = OLD.id;
                  END IF;
                  UPDATE identity.knowledge_review_authorizations
                    SET "State" = 'Revoked', "ProtectedCapability" = ''
                    WHERE "WorkId" = OLD.id AND "State" = 'Approved';
                  UPDATE identity.personal_work_links
                    SET "Active" = FALSE, "EndedAt" = now(), "Version" = "Version" + 1
                    WHERE "WorkId" = OLD.id AND "Active";
                  RETURN OLD;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reattach only to a still-existing questionnaire; never resurrect expired answers.
            migrationBuilder.Sql("""
                LOCK TABLE organizations.work_reports, organizations.work_report_details IN ACCESS EXCLUSIVE MODE;
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM organizations.work_reports r WHERE r."Review" IS NOT NULL
                    AND NOT EXISTS (SELECT 1 FROM organizations.work_report_details d WHERE d."ReportId" = r."Id")) THEN
                    RAISE EXCEPTION 'downgrade_would_erase_retained_reviews';
                  END IF;
                END $$;
                UPDATE organizations.work_report_details AS d
                  SET "Payload" = jsonb_build_object('questions', CASE WHEN jsonb_typeof(d."Payload") = 'array'
                      THEN d."Payload" ELSE d."Payload" -> 'questions' END, 'review', r."Review")
                  FROM organizations.work_reports AS r
                  WHERE r."Id" = d."ReportId" AND r."Review" IS NOT NULL;
                CREATE OR REPLACE FUNCTION identity.end_deleted_work_link() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  UPDATE identity.knowledge_review_authorizations SET "State" = 'Revoked', "ProtectedCapability" = ''
                    WHERE "WorkId" = OLD.id AND "State" = 'Approved';
                  UPDATE identity.personal_work_links SET "Active" = FALSE, "EndedAt" = now(), "Version" = "Version" + 1
                    WHERE "WorkId" = OLD.id AND "Active";
                  RETURN OLD;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "Review",
                schema: "organizations",
                table: "work_reports");
        }
    }
}

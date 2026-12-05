using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersonalWorkKnowledge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "account_link_challenges",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: true),
                    InitiatorStamp = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CandidateStamp = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Consumed = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_link_challenges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_review_authorizations",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConceptIdsJson = table.Column<string>(type: "jsonb", nullable: false),
                    ModelRecipient = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PollHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PersonalId = table.Column<Guid>(type: "uuid", nullable: true),
                    WorkId = table.Column<Guid>(type: "uuid", nullable: true),
                    LinkId = table.Column<Guid>(type: "uuid", nullable: true),
                    PersonalStamp = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    WorkStamp = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CapabilityHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProtectedCapability = table.Column<string>(type: "text", nullable: false),
                    SnapshotJson = table.Column<string>(type: "text", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_review_authorizations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_transfer_policies",
                schema: "organizations",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_transfer_policies", x => x.OrganizationId);
                    table.ForeignKey(
                        name: "FK_knowledge_transfer_policies_companies_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "organizations",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "personal_work_links",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonalId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkId = table.Column<Guid>(type: "uuid", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_personal_work_links", x => x.Id);
                    table.ForeignKey(
                        name: "FK_personal_work_links_users_PersonalId",
                        column: x => x.PersonalId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "private_knowledge_reports",
                schema: "evidence",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    FamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReplacesId = table.Column<Guid>(type: "uuid", nullable: true),
                    Payload = table.Column<string>(type: "text", nullable: false),
                    Digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AppliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Sequence = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_private_knowledge_reports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_private_knowledge_reports_users_PersonalId",
                        column: x => x.PersonalId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "retained_work_knowledge",
                schema: "evidence",
                columns: table => new
                {
                    PersonalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConceptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_retained_work_knowledge", x => new { x.PersonalId, x.ConceptId });
                    table.CheckConstraint("ck_retained_work_value", "\"Value\" IS NULL OR (\"Value\" >= 0 AND \"Value\" <= 1)");
                    table.ForeignKey(
                        name: "FK_retained_work_knowledge_users_PersonalId",
                        column: x => x.PersonalId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_offboarding",
                schema: "identity",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    PerformedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_offboarding", x => x.OwnerId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_account_link_challenges_CodeHash",
                schema: "identity",
                table: "account_link_challenges",
                column: "CodeHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_authorizations_CapabilityHash",
                schema: "identity",
                table: "knowledge_review_authorizations",
                column: "CapabilityHash",
                unique: true,
                filter: "\"CapabilityHash\" <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_authorizations_PersonalId",
                schema: "identity",
                table: "knowledge_review_authorizations",
                column: "PersonalId");

            migrationBuilder.CreateIndex(
                name: "IX_personal_work_links_PersonalId",
                schema: "identity",
                table: "personal_work_links",
                column: "PersonalId",
                unique: true,
                filter: "\"Active\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_personal_work_links_WorkId",
                schema: "identity",
                table: "personal_work_links",
                column: "WorkId",
                unique: true,
                filter: "\"Active\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_private_knowledge_reports_PersonalId_FamilyId",
                schema: "evidence",
                table: "private_knowledge_reports",
                columns: new[] { "PersonalId", "FamilyId" },
                unique: true,
                filter: "\"State\" = 'Applied'");

            migrationBuilder.CreateIndex(
                name: "IX_private_knowledge_reports_PersonalId_Sequence",
                schema: "evidence",
                table: "private_knowledge_reports",
                columns: new[] { "PersonalId", "Sequence" });

            migrationBuilder.Sql("""
                CREATE FUNCTION identity.end_deleted_work_link() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  UPDATE identity.knowledge_review_authorizations
                    SET "State" = 'Revoked', "ProtectedCapability" = ''
                    WHERE "WorkId" = OLD.id AND "State" = 'Approved';
                  UPDATE identity.personal_work_links
                    SET "Active" = FALSE, "EndedAt" = now(), "Version" = "Version" + 1
                    WHERE "WorkId" = OLD.id AND "Active";
                  RETURN OLD;
                END $$;
                CREATE TRIGGER end_work_link_before_delete BEFORE DELETE ON identity.users
                  FOR EACH ROW EXECUTE FUNCTION identity.end_deleted_work_link();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS end_work_link_before_delete ON identity.users; DROP FUNCTION IF EXISTS identity.end_deleted_work_link();");
            migrationBuilder.DropTable(
                name: "account_link_challenges",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "knowledge_review_authorizations",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "knowledge_transfer_policies",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "personal_work_links",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "private_knowledge_reports",
                schema: "evidence");

            migrationBuilder.DropTable(
                name: "retained_work_knowledge",
                schema: "evidence");

            migrationBuilder.DropTable(
                name: "work_offboarding",
                schema: "identity");
        }
    }
}

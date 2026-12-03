using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdministrativeWorkspace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "administration");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                schema: "learning",
                table: "sessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "withdrawn_at",
                schema: "learning",
                table: "pack_versions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "issued_at",
                schema: "learning",
                table: "offline_pack_grants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "account_access",
                schema: "administration",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Suspended = table.Column<bool>(type: "boolean", nullable: false),
                    Banned = table.Column<bool>(type: "boolean", nullable: false),
                    BanUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_access", x => x.OwnerId);
                    table.ForeignKey(
                        name: "FK_account_access_users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "audit_entries",
                schema: "administration",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Actor = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    Scope = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    TargetType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Target = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    Details = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "authoring_drafts",
                schema: "administration",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(101)", maxLength: 101, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    ConceptKey = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Locale = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DefinitionJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PublishedPackId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_authoring_drafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_authoring_drafts_pack_versions_PublishedPackId",
                        column: x => x.PublishedPackId,
                        principalSchema: "learning",
                        principalTable: "pack_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_authoring_drafts_users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_account_access_Role",
                schema: "administration",
                table: "account_access",
                column: "Role");

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_Scope_RecordedAt",
                schema: "administration",
                table: "audit_entries",
                columns: new[] { "Scope", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_TargetId",
                schema: "administration",
                table: "audit_entries",
                column: "TargetId");

            migrationBuilder.CreateIndex(
                name: "IX_authoring_drafts_CreatedBy",
                schema: "administration",
                table: "authoring_drafts",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_authoring_drafts_Key_Revision",
                schema: "administration",
                table: "authoring_drafts",
                columns: new[] { "Key", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_authoring_drafts_PublishedPackId",
                schema: "administration",
                table: "authoring_drafts",
                column: "PublishedPackId");
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION learning.guard_pack_publication() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NEW.state <> 'Draft' OR NEW.version <> 1 OR NEW.withdrawn_at IS NOT NULL THEN
                            RAISE EXCEPTION 'New pack revisions must start as drafts' USING ERRCODE = '23514';
                        END IF;
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'Pack revisions are retained' USING ERRCODE = '23514';
                    END IF;
                    IF (to_jsonb(NEW) - ARRAY['state','reviewer','review_notes','reviewed_digest','reviewed_at','published_at','version','withdrawn_at'])
                        IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['state','reviewer','review_notes','reviewed_digest','reviewed_at','published_at','version','withdrawn_at']) THEN
                        RAISE EXCEPTION 'Pack contents are immutable; create a new revision' USING ERRCODE = '23514';
                    END IF;
                    IF NEW.version <> OLD.version + 1 OR NOT (
                        (OLD.withdrawn_at IS NULL AND NEW.withdrawn_at IS NULL AND ((OLD.state = 'Draft' AND NEW.state = 'Reviewed') OR (OLD.state = 'Reviewed' AND NEW.state = 'Published'))) OR
                        (OLD.state = 'Published' AND NEW.state = 'Published' AND OLD.withdrawn_at IS NULL AND NEW.withdrawn_at IS NOT NULL AND NEW.withdrawn_at >= OLD.published_at AND NEW.published_at IS NOT DISTINCT FROM OLD.published_at)) THEN
                        RAISE EXCEPTION 'Invalid publication transition' USING ERRCODE = '23514';
                    END IF;
                    IF OLD.state IN ('Reviewed', 'Published') AND ROW(NEW.reviewer,NEW.review_notes,NEW.reviewed_digest,NEW.reviewed_at)
                        IS DISTINCT FROM ROW(OLD.reviewer,OLD.review_notes,OLD.reviewed_digest,OLD.reviewed_at) THEN
                        RAISE EXCEPTION 'The original review is immutable' USING ERRCODE = '23514';
                    END IF;
                    IF OLD.state = 'Draft' AND (
                        (SELECT count(*) FROM learning.scenario_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'scenarios') OR
                        (SELECT count(*) FROM learning.exercise_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'scenarios') OR
                        (SELECT count(*) FROM learning.rubric_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'scenarios') OR
                        (SELECT count(*) FROM learning.reference_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'references') OR
                        (SELECT count(*) FROM learning.material_versions WHERE pack_version_id = NEW.id) <> 1) THEN
                        RAISE EXCEPTION 'The complete pack must exist before review' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION learning.guard_pack_publication() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NEW.state <> 'Draft' OR NEW.version <> 1 THEN
                            RAISE EXCEPTION 'New pack revisions must start as drafts' USING ERRCODE = '23514';
                        END IF;
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'Pack revisions are retained' USING ERRCODE = '23514';
                    END IF;
                    IF (to_jsonb(NEW) - ARRAY['state','reviewer','review_notes','reviewed_digest','reviewed_at','published_at','version'])
                        IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['state','reviewer','review_notes','reviewed_digest','reviewed_at','published_at','version']) THEN
                        RAISE EXCEPTION 'Pack contents are immutable; create a new revision' USING ERRCODE = '23514';
                    END IF;
                    IF NEW.version <> OLD.version + 1 OR NOT ((OLD.state = 'Draft' AND NEW.state = 'Reviewed') OR (OLD.state = 'Reviewed' AND NEW.state = 'Published')) THEN
                        RAISE EXCEPTION 'Invalid publication transition' USING ERRCODE = '23514';
                    END IF;
                    IF OLD.state = 'Reviewed' AND ROW(NEW.reviewer,NEW.review_notes,NEW.reviewed_digest,NEW.reviewed_at)
                        IS DISTINCT FROM ROW(OLD.reviewer,OLD.review_notes,OLD.reviewed_digest,OLD.reviewed_at) THEN
                        RAISE EXCEPTION 'The original review is immutable' USING ERRCODE = '23514';
                    END IF;
                    IF OLD.state = 'Draft' AND (
                        (SELECT count(*) FROM learning.scenario_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'scenarios') OR
                        (SELECT count(*) FROM learning.exercise_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'scenarios') OR
                        (SELECT count(*) FROM learning.rubric_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'scenarios') OR
                        (SELECT count(*) FROM learning.reference_versions WHERE pack_version_id = NEW.id) <> jsonb_array_length(NEW.definition_json->'references') OR
                        (SELECT count(*) FROM learning.material_versions WHERE pack_version_id = NEW.id) <> 1) THEN
                        RAISE EXCEPTION 'The complete pack must exist before review' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "account_access",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "audit_entries",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "authoring_drafts",
                schema: "administration");

            migrationBuilder.DropColumn(
                name: "completed_at",
                schema: "learning",
                table: "sessions");

            migrationBuilder.DropColumn(
                name: "withdrawn_at",
                schema: "learning",
                table: "pack_versions");

            migrationBuilder.DropColumn(
                name: "issued_at",
                schema: "learning",
                table: "offline_pack_grants");
        }
    }
}

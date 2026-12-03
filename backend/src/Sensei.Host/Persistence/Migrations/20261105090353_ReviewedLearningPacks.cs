using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReviewedLearningPacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "pack_version_id",
                schema: "learning",
                table: "material_versions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pack_version_id",
                schema: "learning",
                table: "exercise_versions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "rubric_version_id",
                schema: "learning",
                table: "attempts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "scenario_version_id",
                schema: "learning",
                table: "attempts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "pack_versions",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    locale = table.Column<string>(type: "text", nullable: false),
                    concept_id = table.Column<Guid>(type: "uuid", nullable: false),
                    definition_json = table.Column<string>(type: "jsonb", nullable: false),
                    content_digest = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    reviewer = table.Column<string>(type: "text", nullable: true),
                    review_notes = table.Column<string>(type: "text", nullable: true),
                    reviewed_digest = table.Column<string>(type: "text", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pack_versions", x => x.id);
                    table.CheckConstraint("ck_pack_publication", "(state = 'Draft' AND reviewer IS NULL AND review_notes IS NULL AND reviewed_digest IS NULL AND reviewed_at IS NULL AND published_at IS NULL) OR (state IN ('Reviewed','Published') AND reviewer IS NOT NULL AND review_notes IS NOT NULL AND reviewed_digest IS NOT NULL AND reviewed_at IS NOT NULL AND length(trim(reviewer)) > 0 AND length(trim(review_notes)) > 0 AND reviewed_digest = content_digest AND reviewed_at >= created_at AND ((state = 'Reviewed' AND published_at IS NULL) OR (state = 'Published' AND published_at IS NOT NULL AND published_at >= reviewed_at)))");
                    table.CheckConstraint("ck_pack_revision", "revision > 0 AND version > 0 AND content_digest ~ '^[0-9A-F]{64}$'");
                    table.ForeignKey(
                        name: "FK_pack_versions_concepts_concept_id",
                        column: x => x.concept_id,
                        principalSchema: "learning",
                        principalTable: "concepts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reference_versions",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pack_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    url = table.Column<string>(type: "text", nullable: false),
                    section = table.Column<string>(type: "text", nullable: false),
                    source_version = table.Column<string>(type: "text", nullable: false),
                    checked_on = table.Column<DateOnly>(type: "date", nullable: false),
                    summary = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reference_versions", x => x.id);
                    table.UniqueConstraint("AK_reference_versions_pack_version_id_id", x => new { x.pack_version_id, x.id });
                    table.ForeignKey(
                        name: "FK_reference_versions_pack_versions_pack_version_id",
                        column: x => x.pack_version_id,
                        principalSchema: "learning",
                        principalTable: "pack_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rubric_versions",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pack_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    locale = table.Column<string>(type: "text", nullable: false),
                    definition_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rubric_versions", x => x.id);
                    table.UniqueConstraint("AK_rubric_versions_pack_version_id_id", x => new { x.pack_version_id, x.id });
                    table.ForeignKey(
                        name: "FK_rubric_versions_pack_versions_pack_version_id",
                        column: x => x.pack_version_id,
                        principalSchema: "learning",
                        principalTable: "pack_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rubric_references",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pack_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rubric_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_version_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rubric_references", x => x.id);
                    table.ForeignKey(
                        name: "FK_rubric_references_reference_versions_pack_version_id_refere~",
                        columns: x => new { x.pack_version_id, x.reference_version_id },
                        principalSchema: "learning",
                        principalTable: "reference_versions",
                        principalColumns: new[] { "pack_version_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rubric_references_rubric_versions_pack_version_id_rubric_ve~",
                        columns: x => new { x.pack_version_id, x.rubric_version_id },
                        principalSchema: "learning",
                        principalTable: "rubric_versions",
                        principalColumns: new[] { "pack_version_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "scenario_versions",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pack_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    exercise_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rubric_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scenario_versions", x => x.id);
                    table.UniqueConstraint("AK_scenario_versions_exercise_version_id_id_rubric_version_id", x => new { x.exercise_version_id, x.id, x.rubric_version_id });
                    table.ForeignKey(
                        name: "FK_scenario_versions_exercise_versions_exercise_version_id",
                        column: x => x.exercise_version_id,
                        principalSchema: "learning",
                        principalTable: "exercise_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_scenario_versions_rubric_versions_pack_version_id_rubric_ve~",
                        columns: x => new { x.pack_version_id, x.rubric_version_id },
                        principalSchema: "learning",
                        principalTable: "rubric_versions",
                        principalColumns: new[] { "pack_version_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_material_versions_pack_version_id",
                schema: "learning",
                table: "material_versions",
                column: "pack_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_exercise_versions_pack_version_id",
                schema: "learning",
                table: "exercise_versions",
                column: "pack_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_attempts_exercise_version_id_scenario_version_id_rubric_ver~",
                schema: "learning",
                table: "attempts",
                columns: new[] { "exercise_version_id", "scenario_version_id", "rubric_version_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_attempt_rubric_pin",
                schema: "learning",
                table: "attempts",
                sql: "(scenario_version_id IS NULL) = (rubric_version_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_pack_versions_concept_id",
                schema: "learning",
                table: "pack_versions",
                column: "concept_id");

            migrationBuilder.CreateIndex(
                name: "IX_pack_versions_key_revision",
                schema: "learning",
                table: "pack_versions",
                columns: new[] { "key", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reference_versions_pack_version_id_key",
                schema: "learning",
                table: "reference_versions",
                columns: new[] { "pack_version_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rubric_references_pack_version_id_reference_version_id",
                schema: "learning",
                table: "rubric_references",
                columns: new[] { "pack_version_id", "reference_version_id" });

            migrationBuilder.CreateIndex(
                name: "IX_rubric_references_pack_version_id_rubric_version_id",
                schema: "learning",
                table: "rubric_references",
                columns: new[] { "pack_version_id", "rubric_version_id" });

            migrationBuilder.CreateIndex(
                name: "IX_rubric_references_rubric_version_id_reference_version_id",
                schema: "learning",
                table: "rubric_references",
                columns: new[] { "rubric_version_id", "reference_version_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scenario_versions_exercise_version_id",
                schema: "learning",
                table: "scenario_versions",
                column: "exercise_version_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scenario_versions_pack_version_id_position",
                schema: "learning",
                table: "scenario_versions",
                columns: new[] { "pack_version_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scenario_versions_pack_version_id_rubric_version_id",
                schema: "learning",
                table: "scenario_versions",
                columns: new[] { "pack_version_id", "rubric_version_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_attempts_scenario_versions_exercise_version_id_scenario_ver~",
                schema: "learning",
                table: "attempts",
                columns: new[] { "exercise_version_id", "scenario_version_id", "rubric_version_id" },
                principalSchema: "learning",
                principalTable: "scenario_versions",
                principalColumns: new[] { "exercise_version_id", "id", "rubric_version_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_exercise_versions_pack_versions_pack_version_id",
                schema: "learning",
                table: "exercise_versions",
                column: "pack_version_id",
                principalSchema: "learning",
                principalTable: "pack_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_material_versions_pack_versions_pack_version_id",
                schema: "learning",
                table: "material_versions",
                column: "pack_version_id",
                principalSchema: "learning",
                principalTable: "pack_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION learning.guard_pack_publication() RETURNS trigger LANGUAGE plpgsql AS $$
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
                CREATE TRIGGER pack_publication_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.pack_versions
                    FOR EACH ROW EXECUTE FUNCTION learning.guard_pack_publication();

                CREATE FUNCTION learning.guard_curated_member() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE parent_state text;
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        IF OLD.pack_version_id IS NULL THEN RETURN OLD; END IF;
                        RAISE EXCEPTION 'Curated content versions are retained' USING ERRCODE = '23514';
                    END IF;
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD.pack_version_id IS NULL AND NEW.pack_version_id IS NULL THEN RETURN NEW; END IF;
                        IF TG_TABLE_NAME IN ('material_versions','exercise_versions') AND
                            (to_jsonb(NEW) - 'available') IS NOT DISTINCT FROM (to_jsonb(OLD) - 'available') THEN RETURN NEW; END IF;
                        RAISE EXCEPTION 'Curated content is immutable' USING ERRCODE = '23514';
                    END IF;
                    IF NEW.pack_version_id IS NULL THEN RETURN NEW; END IF;
                    SELECT state INTO parent_state FROM learning.pack_versions WHERE id = NEW.pack_version_id FOR UPDATE;
                    IF parent_state IS DISTINCT FROM 'Draft' THEN
                        RAISE EXCEPTION 'Content cannot be added to a reviewed revision' USING ERRCODE = '23514';
                    END IF;
                    IF TG_TABLE_NAME = 'scenario_versions' THEN
                        IF NOT EXISTS (SELECT 1 FROM learning.exercise_versions e JOIN learning.material_versions m ON m.id = e.material_version_id
                            WHERE e.id = NEW.exercise_version_id AND e.pack_version_id = NEW.pack_version_id AND m.pack_version_id = NEW.pack_version_id) THEN
                            RAISE EXCEPTION 'Scenario and material must belong to the same pack' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER curated_material_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.material_versions FOR EACH ROW EXECUTE FUNCTION learning.guard_curated_member();
                CREATE TRIGGER curated_exercise_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.exercise_versions FOR EACH ROW EXECUTE FUNCTION learning.guard_curated_member();
                CREATE TRIGGER curated_reference_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.reference_versions FOR EACH ROW EXECUTE FUNCTION learning.guard_curated_member();
                CREATE TRIGGER curated_rubric_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.rubric_versions FOR EACH ROW EXECUTE FUNCTION learning.guard_curated_member();
                CREATE TRIGGER curated_rubric_reference_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.rubric_references FOR EACH ROW EXECUTE FUNCTION learning.guard_curated_member();
                CREATE TRIGGER curated_scenario_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.scenario_versions FOR EACH ROW EXECUTE FUNCTION learning.guard_curated_member();

                CREATE FUNCTION learning.guard_attempt_content_pin() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' AND ROW(NEW.exercise_version_id,NEW.scenario_version_id,NEW.rubric_version_id)
                        IS DISTINCT FROM ROW(OLD.exercise_version_id,OLD.scenario_version_id,OLD.rubric_version_id) THEN
                        RAISE EXCEPTION 'Attempt content pins are immutable' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (SELECT 1 FROM learning.exercise_versions WHERE id = NEW.exercise_version_id AND pack_version_id IS NOT NULL)
                        AND NEW.scenario_version_id IS NULL THEN
                        RAISE EXCEPTION 'Curated attempts require exact scenario and rubric pins' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER attempt_content_pin_guard BEFORE INSERT OR UPDATE ON learning.attempts FOR EACH ROW EXECUTE FUNCTION learning.guard_attempt_content_pin();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER attempt_content_pin_guard ON learning.attempts;
                DROP FUNCTION learning.guard_attempt_content_pin();
                DROP TRIGGER curated_scenario_guard ON learning.scenario_versions;
                DROP TRIGGER curated_rubric_reference_guard ON learning.rubric_references;
                DROP TRIGGER curated_rubric_guard ON learning.rubric_versions;
                DROP TRIGGER curated_reference_guard ON learning.reference_versions;
                DROP TRIGGER curated_exercise_guard ON learning.exercise_versions;
                DROP TRIGGER curated_material_guard ON learning.material_versions;
                DROP FUNCTION learning.guard_curated_member();
                DROP TRIGGER pack_publication_guard ON learning.pack_versions;
                DROP FUNCTION learning.guard_pack_publication();
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_attempts_scenario_versions_exercise_version_id_scenario_ver~",
                schema: "learning",
                table: "attempts");

            migrationBuilder.DropForeignKey(
                name: "FK_exercise_versions_pack_versions_pack_version_id",
                schema: "learning",
                table: "exercise_versions");

            migrationBuilder.DropForeignKey(
                name: "FK_material_versions_pack_versions_pack_version_id",
                schema: "learning",
                table: "material_versions");

            migrationBuilder.DropTable(
                name: "rubric_references",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "scenario_versions",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "reference_versions",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "rubric_versions",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "pack_versions",
                schema: "learning");

            migrationBuilder.DropIndex(
                name: "IX_material_versions_pack_version_id",
                schema: "learning",
                table: "material_versions");

            migrationBuilder.DropIndex(
                name: "IX_exercise_versions_pack_version_id",
                schema: "learning",
                table: "exercise_versions");

            migrationBuilder.DropIndex(
                name: "IX_attempts_exercise_version_id_scenario_version_id_rubric_ver~",
                schema: "learning",
                table: "attempts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attempt_rubric_pin",
                schema: "learning",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "pack_version_id",
                schema: "learning",
                table: "material_versions");

            migrationBuilder.DropColumn(
                name: "pack_version_id",
                schema: "learning",
                table: "exercise_versions");

            migrationBuilder.DropColumn(
                name: "rubric_version_id",
                schema: "learning",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "scenario_version_id",
                schema: "learning",
                table: "attempts");
        }
    }
}

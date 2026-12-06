using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PracticeScenariosAndAssessmentReset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "assessment_epoch",
                schema: "evidence",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Token = table.Column<Guid>(type: "uuid", nullable: false),
                    ResetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assessment_epoch", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "practice_runs",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_key = table.Column<string>(type: "text", nullable: false),
                    definition_hash = table.Column<string>(type: "text", nullable: false),
                    definition_json = table.Column<string>(type: "jsonb", nullable: false),
                    locale = table.Column<string>(type: "text", nullable: false),
                    variant = table.Column<int>(type: "integer", nullable: false),
                    step = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    state_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practice_runs", x => x.id);
                    table.UniqueConstraint("AK_practice_runs_owner_id_id", x => new { x.owner_id, x.id });
                    table.ForeignKey(
                        name: "FK_practice_runs_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "practice_code_jobs",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    source_hash = table.Column<string>(type: "text", nullable: false),
                    test_version = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    passed = table.Column<bool>(type: "boolean", nullable: true),
                    output = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practice_code_jobs", x => x.id);
                    table.ForeignKey(
                        name: "FK_practice_code_jobs_practice_runs_owner_id_run_id",
                        columns: x => new { x.owner_id, x.run_id },
                        principalSchema: "learning",
                        principalTable: "practice_runs",
                        principalColumns: new[] { "owner_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_practice_code_jobs_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "practice_evidence",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    concept_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    family = table.Column<string>(type: "text", nullable: false),
                    definition_hash = table.Column<string>(type: "text", nullable: false),
                    policy = table.Column<string>(type: "text", nullable: false),
                    score = table.Column<double>(type: "double precision", nullable: false),
                    weight = table.Column<double>(type: "double precision", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practice_evidence", x => x.id);
                    table.ForeignKey(
                        name: "FK_practice_evidence_concepts_concept_id",
                        column: x => x.concept_id,
                        principalSchema: "learning",
                        principalTable: "concepts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_practice_evidence_practice_runs_owner_id_run_id",
                        columns: x => new { x.owner_id, x.run_id },
                        principalSchema: "learning",
                        principalTable: "practice_runs",
                        principalColumns: new[] { "owner_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_practice_evidence_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "practice_receipts",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    digest = table.Column<string>(type: "text", nullable: false),
                    response_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practice_receipts", x => x.id);
                    table.ForeignKey(
                        name: "FK_practice_receipts_practice_runs_owner_id_run_id",
                        columns: x => new { x.owner_id, x.run_id },
                        principalSchema: "learning",
                        principalTable: "practice_runs",
                        principalColumns: new[] { "owner_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_practice_receipts_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_practice_code_jobs_owner_id_run_id",
                schema: "learning",
                table: "practice_code_jobs",
                columns: new[] { "owner_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "IX_practice_code_jobs_state",
                schema: "learning",
                table: "practice_code_jobs",
                column: "state");

            migrationBuilder.CreateIndex(
                name: "IX_practice_evidence_concept_id",
                schema: "learning",
                table: "practice_evidence",
                column: "concept_id");

            migrationBuilder.CreateIndex(
                name: "IX_practice_evidence_owner_id_run_id",
                schema: "learning",
                table: "practice_evidence",
                columns: new[] { "owner_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "IX_practice_evidence_run_id_concept_id",
                schema: "learning",
                table: "practice_evidence",
                columns: new[] { "run_id", "concept_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_practice_receipts_owner_id_run_id",
                schema: "learning",
                table: "practice_receipts",
                columns: new[] { "owner_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "IX_practice_runs_owner_id_created_at",
                schema: "learning",
                table: "practice_runs",
                columns: new[] { "owner_id", "created_at" });
            // Authorized reset of invalid test assessments. No CASCADE: the allowlist must stay explicit.
            // Accounts, links, organizations, preferences, reading state and all editorial content remain.
            migrationBuilder.Sql("""
                TRUNCATE TABLE
                    learning.assessment_feedback_revisions, learning.assessment_invocations, learning.assessment_jobs,
                    evidence.knowledge_changes, evidence.knowledge_contributions, evidence.code_quiz_contributions,
                    evidence.status_revisions, evidence.observations, evidence.knowledge_states, evidence.self_review_allowances,
                    evidence.code_quiz_assessments, evidence.private_knowledge_reports, evidence.retained_work_knowledge,
                    identity.knowledge_review_authorizations,
                    learning.results, learning.events, learning.attempts, learning.session_items, learning.sessions,
                    learning.operation_receipts, learning.sync_changes, learning.sync_heads, learning.sync_receipts,
                    learning.offline_pack_grants;
                INSERT INTO evidence.assessment_epoch ("Id", "Token", "ResetAt") VALUES (1, gen_random_uuid(), CURRENT_TIMESTAMP);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "assessment_epoch",
                schema: "evidence");

            migrationBuilder.DropTable(
                name: "practice_code_jobs",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "practice_evidence",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "practice_receipts",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "practice_runs",
                schema: "learning");
        }
    }
}

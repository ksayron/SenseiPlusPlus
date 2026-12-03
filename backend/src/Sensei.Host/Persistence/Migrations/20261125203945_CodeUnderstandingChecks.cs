using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CodeUnderstandingChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "code_quiz_assessments",
                schema: "evidence",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "text", nullable: false),
                    payload_json = table.Column<string>(type: "text", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    impact_json = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_code_quiz_assessments", x => x.id);
                    table.UniqueConstraint("AK_code_quiz_assessments_owner_id_id", x => new { x.owner_id, x.id });
                    table.ForeignKey(
                        name: "FK_code_quiz_assessments_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "developer_focus",
                schema: "learning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Specialization = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Stack = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_developer_focus", x => x.Id);
                    table.ForeignKey(
                        name: "FK_developer_focus_users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "code_quiz_contributions",
                schema: "evidence",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    concept_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    score = table.Column<double>(type: "double precision", nullable: false),
                    assisted = table.Column<bool>(type: "boolean", nullable: false),
                    answer_aware = table.Column<bool>(type: "boolean", nullable: false),
                    policy_version = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_code_quiz_contributions", x => x.id);
                    table.CheckConstraint("ck_code_quiz_score", "score >= 0 AND score <= 1");
                    table.ForeignKey(
                        name: "FK_code_quiz_contributions_code_quiz_assessments_owner_id_asse~",
                        columns: x => new { x.owner_id, x.assessment_id },
                        principalSchema: "evidence",
                        principalTable: "code_quiz_assessments",
                        principalColumns: new[] { "owner_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_code_quiz_contributions_concepts_concept_id",
                        column: x => x.concept_id,
                        principalSchema: "learning",
                        principalTable: "concepts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_code_quiz_contributions_observations_owner_id_concept_id_ob~",
                        columns: x => new { x.owner_id, x.concept_id, x.observation_id },
                        principalSchema: "evidence",
                        principalTable: "observations",
                        principalColumns: new[] { "owner_id", "concept_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_code_quiz_assessments_owner_id_received_at",
                schema: "evidence",
                table: "code_quiz_assessments",
                columns: new[] { "owner_id", "received_at" });

            migrationBuilder.CreateIndex(
                name: "IX_code_quiz_contributions_concept_id",
                schema: "evidence",
                table: "code_quiz_contributions",
                column: "concept_id");

            migrationBuilder.CreateIndex(
                name: "IX_code_quiz_contributions_owner_id_assessment_id",
                schema: "evidence",
                table: "code_quiz_contributions",
                columns: new[] { "owner_id", "assessment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_code_quiz_contributions_owner_id_concept_id_observation_id",
                schema: "evidence",
                table: "code_quiz_contributions",
                columns: new[] { "owner_id", "concept_id", "observation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_code_quiz_contributions_owner_id_stage_fingerprint_concept_~",
                schema: "evidence",
                table: "code_quiz_contributions",
                columns: new[] { "owner_id", "stage_fingerprint", "concept_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_developer_focus_OwnerId",
                schema: "learning",
                table: "developer_focus",
                column: "OwnerId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "code_quiz_contributions",
                schema: "evidence");

            migrationBuilder.DropTable(
                name: "developer_focus",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "code_quiz_assessments",
                schema: "evidence");
        }
    }
}

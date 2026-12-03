using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MockInterviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "interviews");

            migrationBuilder.CreateTable(
                name: "sessions",
                schema: "interviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mode = table.Column<string>(type: "text", nullable: false),
                    target_kind = table.Column<string>(type: "text", nullable: false),
                    target = table.Column<string>(type: "text", nullable: false),
                    level = table.Column<string>(type: "text", nullable: false),
                    language = table.Column<string>(type: "text", nullable: false),
                    plan_version = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    followup_round = table.Column<bool>(type: "boolean", nullable: false),
                    allow_followups = table.Column<bool>(type: "boolean", nullable: false),
                    active_question_id = table.Column<Guid>(type: "uuid", nullable: true),
                    failure = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_sessions", x => x.id);
                    table.ForeignKey(
                        name: "FK_sessions_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "command_receipts",
                schema: "interviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    audio_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: true),
                    guest = table.Column<bool>(type: "boolean", nullable: false),
                    action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_command_receipts", x => x.id);
                    table.ForeignKey(
                        name: "FK_command_receipts_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "interviews",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "feedback",
                schema: "interviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    score = table.Column<int>(type: "integer", nullable: true),
                    summary = table.Column<string>(type: "text", nullable: false),
                    evidence = table.Column<string>(type: "text", nullable: false),
                    next_step = table.Column<string>(type: "text", nullable: false),
                    followup = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_feedback", x => x.id);
                    table.ForeignKey(
                        name: "FK_feedback_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "interviews",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "guest_grants",
                schema: "interviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invitation_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    session_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    invitation_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_guest_grants", x => x.id);
                    table.ForeignKey(
                        name: "FK_guest_grants_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "interviews",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "questions",
                schema: "interviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    position = table.Column<int>(type: "integer", nullable: false),
                    topic = table.Column<string>(type: "text", nullable: false),
                    prompt = table.Column<string>(type: "text", nullable: false),
                    rubric = table.Column<string>(type: "text", nullable: false),
                    explanation = table.Column<string>(type: "text", nullable: false),
                    answer = table.Column<string>(type: "text", nullable: false),
                    assisted = table.Column<bool>(type: "boolean", nullable: false),
                    assessment_pending = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_questions", x => x.id);
                    table.ForeignKey(
                        name: "FK_questions_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "interviews",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "turns",
                schema: "interviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: true),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    speaker = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_turns", x => x.id);
                    table.ForeignKey(
                        name: "FK_turns_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "interviews",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_command_receipts_session_id_operation_id",
                schema: "interviews",
                table: "command_receipts",
                columns: new[] { "session_id", "operation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_feedback_session_id_question_id",
                schema: "interviews",
                table: "feedback",
                columns: new[] { "session_id", "question_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_guest_grants_invitation_hash",
                schema: "interviews",
                table: "guest_grants",
                column: "invitation_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_guest_grants_session_id",
                schema: "interviews",
                table: "guest_grants",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "IX_questions_session_id_position",
                schema: "interviews",
                table: "questions",
                columns: new[] { "session_id", "position" });

            migrationBuilder.CreateIndex(
                name: "IX_sessions_owner_id_created_at",
                schema: "interviews",
                table: "sessions",
                columns: new[] { "owner_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_sessions_status",
                schema: "interviews",
                table: "sessions",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_turns_session_id_operation_id",
                schema: "interviews",
                table: "turns",
                columns: new[] { "session_id", "operation_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "command_receipts",
                schema: "interviews");

            migrationBuilder.DropTable(
                name: "feedback",
                schema: "interviews");

            migrationBuilder.DropTable(
                name: "guest_grants",
                schema: "interviews");

            migrationBuilder.DropTable(
                name: "questions",
                schema: "interviews");

            migrationBuilder.DropTable(
                name: "turns",
                schema: "interviews");

            migrationBuilder.DropTable(
                name: "sessions",
                schema: "interviews");
        }
    }
}

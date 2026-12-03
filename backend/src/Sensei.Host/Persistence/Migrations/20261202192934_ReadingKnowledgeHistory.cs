using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReadingKnowledgeHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "knowledge_changes",
                schema: "evidence",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    impacts_json = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_changes", x => x.id);
                    table.ForeignKey(
                        name: "FK_knowledge_changes_attempts_owner_id_attempt_id",
                        columns: x => new { x.owner_id, x.attempt_id },
                        principalSchema: "learning",
                        principalTable: "attempts",
                        principalColumns: new[] { "owner_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_knowledge_changes_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_changes_owner_id_attempt_id",
                schema: "evidence",
                table: "knowledge_changes",
                columns: new[] { "owner_id", "attempt_id" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_changes_owner_id_received_at",
                schema: "evidence",
                table: "knowledge_changes",
                columns: new[] { "owner_id", "received_at" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "knowledge_changes", schema: "evidence");
        }
    }
}

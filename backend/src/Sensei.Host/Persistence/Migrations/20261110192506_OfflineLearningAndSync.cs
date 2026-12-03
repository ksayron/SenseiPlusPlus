using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfflineLearningAndSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_sessions_owner_id",
                schema: "learning",
                table: "sessions");

            migrationBuilder.CreateTable(
                name: "offline_devices",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_offline_devices", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "offline_pack_grants",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    digest = table.Column<string>(type: "text", nullable: false),
                    content_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_offline_pack_grants", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "preferences",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    concept_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interested = table.Column<bool>(type: "boolean", nullable: false),
                    self_assessment = table.Column<string>(type: "text", nullable: true),
                    assessment_version = table.Column<int>(type: "integer", nullable: false),
                    interest_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_preferences", x => x.id);
                    table.ForeignKey(
                        name: "FK_preferences_concepts_concept_id",
                        column: x => x.concept_id,
                        principalSchema: "learning",
                        principalTable: "concepts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sync_heads",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    digest = table.Column<string>(type: "text", nullable: false),
                    snapshot_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_heads", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sync_receipts",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    digest = table.Column<string>(type: "text", nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_receipts", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sessions_owner_id",
                schema: "learning",
                table: "sessions",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_offline_devices_owner_id_id",
                schema: "learning",
                table: "offline_devices",
                columns: new[] { "owner_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_offline_pack_grants_owner_id_digest",
                schema: "learning",
                table: "offline_pack_grants",
                columns: new[] { "owner_id", "digest" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_preferences_concept_id",
                schema: "learning",
                table: "preferences",
                column: "concept_id");

            migrationBuilder.CreateIndex(
                name: "IX_preferences_owner_id_concept_id",
                schema: "learning",
                table: "preferences",
                columns: new[] { "owner_id", "concept_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sync_receipts_owner_id_operation_id",
                schema: "learning",
                table: "sync_receipts",
                columns: new[] { "owner_id", "operation_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "offline_devices",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "offline_pack_grants",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "preferences",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "sync_heads",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "sync_receipts",
                schema: "learning");

            migrationBuilder.DropIndex(
                name: "IX_sessions_owner_id",
                schema: "learning",
                table: "sessions");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_owner_id",
                schema: "learning",
                table: "sessions",
                column: "owner_id",
                unique: true,
                filter: "state IN ('Active', 'Paused')");
        }
    }
}

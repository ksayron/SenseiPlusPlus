using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeparateMaterialReading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "material_concepts",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    concept_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_concepts", x => x.id);
                    table.ForeignKey(
                        name: "FK_material_concepts_concepts_concept_id",
                        column: x => x.concept_id,
                        principalSchema: "learning",
                        principalTable: "concepts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_material_concepts_material_versions_material_version_id",
                        column: x => x.material_version_id,
                        principalSchema: "learning",
                        principalTable: "material_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "material_reading",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_read = table.Column<bool>(type: "boolean", nullable: false),
                    is_bookmarked = table.Column<bool>(type: "boolean", nullable: false),
                    block_index = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_reading", x => x.id);
                    table.ForeignKey(
                        name: "FK_material_reading_material_versions_material_version_id",
                        column: x => x.material_version_id,
                        principalSchema: "learning",
                        principalTable: "material_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_material_reading_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_material_concepts_concept_id",
                schema: "learning",
                table: "material_concepts",
                column: "concept_id");

            migrationBuilder.CreateIndex(
                name: "IX_material_concepts_material_version_id_concept_id",
                schema: "learning",
                table: "material_concepts",
                columns: new[] { "material_version_id", "concept_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_material_reading_material_version_id",
                schema: "learning",
                table: "material_reading",
                column: "material_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_material_reading_owner_id_material_version_id",
                schema: "learning",
                table: "material_reading",
                columns: new[] { "owner_id", "material_version_id" },
                unique: true);
            // Existing visits remain visits; no article is inferred to be read.
            migrationBuilder.Sql("""
                INSERT INTO learning.material_concepts (id, material_version_id, concept_id)
                SELECT md5('material-concept:' || id::text || ':' || concept_id::text)::uuid, id, concept_id
                FROM learning.material_versions;
                INSERT INTO learning.material_reading (id, owner_id, material_version_id, last_opened_at, is_read, is_bookmarked, block_index, version)
                SELECT md5('reading:' || e.owner_id::text || ':' || e.material_version_id::text)::uuid,
                       e.owner_id, e.material_version_id, max(e.received_at), false, false, 0, 1
                FROM learning.events e
                JOIN learning.material_versions m ON m.id = e.material_version_id
                JOIN identity.users u ON u.id = e.owner_id
                WHERE e.kind = 'MaterialViewed'
                GROUP BY e.owner_id, e.material_version_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "material_concepts",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "material_reading",
                schema: "learning");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationsAndAccountTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "organizations");

            migrationBuilder.AddColumn<string>(
                name: "account_type",
                schema: "identity",
                table: "users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Personal");

            migrationBuilder.AddColumn<Guid>(
                name: "organization_id",
                schema: "identity",
                table: "users",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "companies",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_companies", x => x.id);
                    table.CheckConstraint("ck_company_id", "id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_company_version", "version >= 1");
                });

            migrationBuilder.CreateTable(
                name: "managers",
                schema: "organizations",
                columns: table => new
                {
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_managers", x => x.organization_id);
                    table.ForeignKey(
                        name: "FK_managers_companies_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "organizations",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_managers_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    summary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projects", x => x.id);
                    table.UniqueConstraint("AK_projects_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_project_version", "version >= 1");
                    table.ForeignKey(
                        name: "FK_projects_companies_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "organizations",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "repositories",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    remote = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_repositories", x => x.id);
                    table.UniqueConstraint("AK_repositories_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "FK_repositories_companies_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "organizations",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_members",
                schema: "organizations",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_members", x => new { x.project_id, x.owner_id });
                    table.UniqueConstraint("AK_project_members_organization_id_project_id_owner_id", x => new { x.organization_id, x.project_id, x.owner_id });
                    table.CheckConstraint("ck_project_role", "role IN ('Lead', 'Developer', 'Observer')");
                    table.ForeignKey(
                        name: "FK_project_members_projects_organization_id_project_id",
                        columns: x => new { x.organization_id, x.project_id },
                        principalSchema: "organizations",
                        principalTable: "projects",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_members_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_repositories",
                schema: "organizations",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_repositories", x => new { x.project_id, x.repository_id });
                    table.UniqueConstraint("AK_project_repositories_organization_id_project_id_repository_~", x => new { x.organization_id, x.project_id, x.repository_id });
                    table.ForeignKey(
                        name: "FK_project_repositories_projects_organization_id_project_id",
                        columns: x => new { x.organization_id, x.project_id },
                        principalSchema: "organizations",
                        principalTable: "projects",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_repositories_repositories_organization_id_repositor~",
                        columns: x => new { x.organization_id, x.repository_id },
                        principalSchema: "organizations",
                        principalTable: "repositories",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "repository_assignments",
                schema: "organizations",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_repository_assignments", x => new { x.project_id, x.repository_id, x.owner_id });
                    table.ForeignKey(
                        name: "FK_repository_assignments_project_members_organization_id_proj~",
                        columns: x => new { x.organization_id, x.project_id, x.owner_id },
                        principalSchema: "organizations",
                        principalTable: "project_members",
                        principalColumns: new[] { "organization_id", "project_id", "owner_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_repository_assignments_project_repositories_organization_id~",
                        columns: x => new { x.organization_id, x.project_id, x.repository_id },
                        principalSchema: "organizations",
                        principalTable: "project_repositories",
                        principalColumns: new[] { "organization_id", "project_id", "repository_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_users_organization_id",
                schema: "identity",
                table: "users",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ux_users_id_organization",
                schema: "identity",
                table: "users",
                columns: new[] { "id", "organization_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_account_company",
                schema: "identity",
                table: "users",
                sql: "(account_type = 'Personal' AND organization_id IS NULL) OR (account_type = 'Work' AND organization_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_managers_owner_id",
                schema: "organizations",
                table: "managers",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_project_members_owner_id",
                schema: "organizations",
                table: "project_members",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_project_repositories_organization_id_repository_id",
                schema: "organizations",
                table: "project_repositories",
                columns: new[] { "organization_id", "repository_id" });

            migrationBuilder.CreateIndex(
                name: "IX_repositories_organization_id_remote",
                schema: "organizations",
                table: "repositories",
                columns: new[] { "organization_id", "remote" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_repository_assignments_organization_id_project_id_owner_id",
                schema: "organizations",
                table: "repository_assignments",
                columns: new[] { "organization_id", "project_id", "owner_id" });

            migrationBuilder.CreateIndex(
                name: "IX_repository_assignments_organization_id_project_id_repositor~",
                schema: "organizations",
                table: "repository_assignments",
                columns: new[] { "organization_id", "project_id", "repository_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_users_companies_organization_id",
                schema: "identity",
                table: "users",
                column: "organization_id",
                principalSchema: "organizations",
                principalTable: "companies",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            // Composite owner/company constraints preserve nullable Personal organization IDs.
            // EF alternate keys would incorrectly force that nullable identity column to NOT NULL.
            migrationBuilder.Sql("""
                ALTER TABLE organizations.managers ADD CONSTRAINT fk_manager_work_company
                    FOREIGN KEY (owner_id, organization_id) REFERENCES identity.users (id, organization_id) ON DELETE RESTRICT;
                ALTER TABLE organizations.project_members ADD CONSTRAINT fk_project_member_work_company
                    FOREIGN KEY (owner_id, organization_id) REFERENCES identity.users (id, organization_id) ON DELETE RESTRICT;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_users_companies_organization_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropTable(
                name: "managers",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "repository_assignments",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "project_members",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "project_repositories",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "repositories",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "companies",
                schema: "organizations");

            migrationBuilder.DropIndex(
                name: "IX_users_organization_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ux_users_id_organization",
                schema: "identity",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_account_company",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "account_type",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "organization_id",
                schema: "identity",
                table: "users");
        }
    }
}

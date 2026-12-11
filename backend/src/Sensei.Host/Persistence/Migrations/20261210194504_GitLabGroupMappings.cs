using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GitLabGroupMappings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gitlab_group_mappings",
                schema: "organizations",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupPath = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    ProviderGroupId = table.Column<long>(type: "bigint", nullable: false),
                    Origin = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gitlab_group_mappings", x => new { x.OrganizationId, x.InstanceId, x.GroupPath });
                    table.ForeignKey(
                        name: "FK_gitlab_group_mappings_gitlab_configuration_OrganizationId_I~",
                        columns: x => new { x.OrganizationId, x.InstanceId },
                        principalSchema: "organizations",
                        principalTable: "gitlab_configuration",
                        principalColumns: new[] { "OrganizationId", "InstanceId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_gitlab_group_mappings_projects_OrganizationId_ProjectId",
                        columns: x => new { x.OrganizationId, x.ProjectId },
                        principalSchema: "organizations",
                        principalTable: "projects",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_group_mappings_OrganizationId_InstanceId_ProviderGro~",
                schema: "organizations",
                table: "gitlab_group_mappings",
                columns: new[] { "OrganizationId", "InstanceId", "ProviderGroupId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_group_mappings_OrganizationId_ProjectId",
                schema: "organizations",
                table: "gitlab_group_mappings",
                columns: new[] { "OrganizationId", "ProjectId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gitlab_group_mappings",
                schema: "organizations");
        }
    }
}
